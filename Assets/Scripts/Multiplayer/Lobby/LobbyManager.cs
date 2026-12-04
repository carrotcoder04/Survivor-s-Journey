using System;
using Fusion;
using UnityEngine;
using Localizations;

namespace Network.Photon
{
    /// <summary>
    /// Why a Start request cannot be accepted. Evaluated identically on the client (for immediate
    /// feedback) and on the server (authoritative), and sent back to the requester when rejected.
    /// </summary>
    public enum LobbyStartBlocker
    {
        None = 0,
        NotInLobby = 1,
        NotRoomLeader = 2,
        NotEnoughPlayers = 3,
        PlayersNotReady = 4,
        MatchAlreadyStarted = 5
    }

    /// <summary>
    /// Owns authoritative dedicated-server lobby state. Only StateAuthority writes it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyManager : NetworkBehaviour
    {
        public const int MaxPlayers = 4;

        [Networked, Capacity(MaxPlayers)]
        public NetworkArray<LobbyPlayerData> Players => default;

        [Networked]
        public NetworkBool GameStarted { get; private set; }

        /// <summary>Set by the dedicated server from the backend (Match:MinPlayersToStart, 1 when testing alone).</summary>
        [Networked]
        private int _minPlayersToStart { get; set; }

        [Networked, OnChangedRender(nameof(OnNetworkStateChanged))]
        public PlayerRef RoomLeader { get; private set; }

        [Networked, OnChangedRender(nameof(OnNetworkStateChanged))]
        private int _stateVersion { get; set; }

        public event Action<LobbyManager> StateChanged;
        public event Action<LobbyManager> MatchStarted;
        public event Action<LobbyStartBlocker> StartRejected;

        public int RequiredPlayersToStart => Mathf.Max(1, _minPlayersToStart);

        private void OnDestroy()
        {
            StateChanged = null;
            MatchStarted = null;
            StartRejected = null;
        }

        public override void Spawned()
        {
            FusionLauncher.Active?.RegisterLobbyManager(this);
        }

        /// <summary>Server only, right after spawn: room rules the backend sent with the room.</summary>
        public void ConfigureRules(int minPlayersToStart)
        {
            if (HasStateAuthority)
                _minPlayersToStart = Mathf.Clamp(minPlayersToStart, 1, MaxPlayers);
        }

        public bool AssignSlot(PlayerRef player, string playerName, int characterId, byte characterClass)
        {
            if (!HasStateAuthority || GameStarted)
                return false;

            if (FindSlot(player) >= 0)
                return true;

            int slotIndex = FindAssignmentSlot(player);
            if (slotIndex < 0)
                return false;

            bool becomesRoomLeader = !RoomLeader.IsRealPlayer;
            Players.Set(slotIndex, new LobbyPlayerData
            {
                PlayerRef = player,
                IsOccupied = true,
                IsReady = becomesRoomLeader,
                NickName = NormalizePlayerName(playerName, player),
                CharacterId = characterId,
                CharacterClass = characterClass
            });

            if (becomesRoomLeader)
            {
                RoomLeader = player;
                Debug.Log($"[LOBBY] Player {player} assigned as RoomLeader and marked ready.");
            }

            IncrementStateVersion();
            NotifyStateChangedOnAuthority();
            Debug.Log($"[LOBBY] Player {player} assigned to slot {slotIndex}.");
            return true;
        }

        public bool RemovePlayer(PlayerRef player)
        {
            if (!HasStateAuthority)
                return false;

            int slotIndex = FindSlot(player);
            if (slotIndex < 0)
                return false;

            Players.Set(slotIndex, default);
            if (RoomLeader == player)
            {
                RoomLeader = FindLowestOccupiedPlayer();
                EnsureRoomLeaderReady(RoomLeader);
                Debug.Log($"[LOBBY] RoomLeader changed to {RoomLeader}.");
            }

            IncrementStateVersion();
            NotifyStateChangedOnAuthority();
            Debug.Log($"[LOBBY] Player {player} removed from slot {slotIndex}.");
            return true;
        }

        /// <summary>
        /// Server, match started: the player's connection is gone but their slot stays theirs to rejoin.
        /// </summary>
        public bool MarkDisconnected(PlayerRef player)
        {
            if (!HasStateAuthority || !GameStarted)
                return false;

            int slotIndex = FindSlot(player);
            if (slotIndex < 0)
                return false;

            LobbyPlayerData data = Players[slotIndex];
            if (data.IsDisconnected)
                return true;

            data.IsDisconnected = true;
            Players.Set(slotIndex, data);
            IncrementStateVersion();
            NotifyStateChangedOnAuthority();
            Debug.Log($"[LOBBY] Player {player} in slot {slotIndex} disconnected; the slot is kept for a rejoin.");
            return true;
        }

        /// <summary>
        /// Server, match started: <paramref name="player"/> is the new connection of the character in
        /// <paramref name="slotIndex"/>. The slot (and room leadership) moves to it.
        /// </summary>
        public bool ReconnectSlot(int slotIndex, PlayerRef player)
        {
            if (!HasStateAuthority || !TryGetPlayer(slotIndex, out LobbyPlayerData data))
                return false;

            PlayerRef previous = data.PlayerRef;
            data.PlayerRef = player;
            data.IsDisconnected = false;
            Players.Set(slotIndex, data);
            if (RoomLeader == previous)
                RoomLeader = player;

            IncrementStateVersion();
            NotifyStateChangedOnAuthority();
            Debug.Log($"[LOBBY] Character {data.CharacterId} rejoined slot {slotIndex} as {player} (was {previous}).");
            return true;
        }

        /// <summary>Slot of the backend character <paramref name="characterId"/>, or -1.</summary>
        public int FindSlotByCharacterId(int characterId)
        {
            if (characterId <= 0)
                return -1;

            for (int i = 0; i < MaxPlayers; i++)
            {
                LobbyPlayerData data = Players[i];
                if (data.IsOccupied && data.CharacterId == characterId)
                    return i;
            }

            return -1;
        }

        /// <summary>Occupied slots whose player is connected right now.</summary>
        public int CountConnectedPlayers()
        {
            int count = 0;
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (Players[i].IsOccupied && !Players[i].IsDisconnected)
                    count++;
            }

            return count;
        }

        public int CountPlayers()
        {
            int count = 0;
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (Players[i].IsOccupied)
                    count++;
            }

            return count;
        }

        public int CountReadyPlayers()
        {
            int count = 0;
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (Players[i].IsOccupied && Players[i].IsReady)
                    count++;
            }

            return count;
        }

        public bool AreAllPlayersReady()
        {
            int playerCount = CountPlayers();
            return playerCount >= RequiredPlayersToStart && CountReadyPlayers() == playerCount;
        }

        public bool IsLocalPlayerReady()
        {
            return Runner != null
                && TryGetPlayer(FindSlot(Runner.LocalPlayer), out LobbyPlayerData player)
                && player.IsReady;
        }

        public bool IsLocalRoomLeader()
        {
            return Runner != null
                && RoomLeader.IsRealPlayer
                && Runner.LocalPlayer == RoomLeader;
        }

        public void RequestReadyState(bool isReady)
        {
            if (GameStarted || Runner == null)
                return;

            RPC_SetReady(isReady);
        }

        public bool RequestStartMatch()
        {
            if (Runner == null || GetStartBlocker(Runner.LocalPlayer) != LobbyStartBlocker.None)
                return false;

            RPC_RequestStartMatch();
            return true;
        }

        public LobbyStartBlocker GetStartBlocker(PlayerRef requestingPlayer)
        {
            if (GameStarted)
                return LobbyStartBlocker.MatchAlreadyStarted;
            if (FindSlot(requestingPlayer) < 0)
                return LobbyStartBlocker.NotInLobby;
            if (!RoomLeader.IsRealPlayer || requestingPlayer != RoomLeader)
                return LobbyStartBlocker.NotRoomLeader;
            if (CountPlayers() < RequiredPlayersToStart)
                return LobbyStartBlocker.NotEnoughPlayers;
            if (CountReadyPlayers() != CountPlayers())
                return LobbyStartBlocker.PlayersNotReady;

            return LobbyStartBlocker.None;
        }

        public static string DescribeStartBlocker(LobbyStartBlocker blocker)
        {
            switch (blocker)
            {
                case LobbyStartBlocker.NotInLobby:
                    return Loc.Get("room.blocker.not_in_lobby");
                case LobbyStartBlocker.NotRoomLeader:
                    return Loc.Get("room.blocker.not_leader");
                case LobbyStartBlocker.NotEnoughPlayers:
                    return Loc.Get("room.blocker.not_enough");
                case LobbyStartBlocker.PlayersNotReady:
                    return Loc.Get("room.blocker.not_ready");
                case LobbyStartBlocker.MatchAlreadyStarted:
                    return Loc.Get("room.blocker.started");
                default:
                    return string.Empty;
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_SetReady(bool isReady, RpcInfo info = default)
        {
            SetReadyState(info.Source, isReady);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestStartMatch(RpcInfo info = default)
        {
            LobbyStartBlocker blocker = TryStartMatch(info.Source);
            if (blocker == LobbyStartBlocker.None)
                return;

            Debug.LogWarning($"[LOBBY] Rejected start request from {info.Source}: {blocker}.");
            if (info.Source.IsRealPlayer)
                RPC_NotifyStartRejected(info.Source, (int)blocker);
        }

        /// <summary>
        /// Targeted to the requesting client only; lobby state itself stays in networked properties.
        /// </summary>
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_NotifyStartRejected([RpcTarget] PlayerRef target, int blocker)
        {
            StartRejected?.Invoke((LobbyStartBlocker)blocker);
        }

        private LobbyStartBlocker TryStartMatch(PlayerRef requestingPlayer)
        {
            if (!HasStateAuthority || Runner == null || !Runner.IsServer)
                return LobbyStartBlocker.NotInLobby;

            LobbyStartBlocker blocker = GetStartBlocker(requestingPlayer);
            if (blocker != LobbyStartBlocker.None)
                return blocker;

            GameStarted = true;
            IncrementStateVersion();
            NotifyStateChangedOnAuthority();
            Debug.Log($"[LOBBY] Match start accepted from RoomLeader {requestingPlayer}.");
            MatchStarted?.Invoke(this);
            return LobbyStartBlocker.None;
        }

        public int FindSlot(PlayerRef player)
        {
            for (int i = 0; i < MaxPlayers; i++)
            {
                LobbyPlayerData data = Players[i];
                // A disconnected slot still holds the old connection, which is gone: it never matches.
                if (data.IsOccupied && !data.IsDisconnected && data.PlayerRef == player)
                    return i;
            }

            return -1;
        }

        public bool TryGetPlayer(int slotIndex, out LobbyPlayerData player)
        {
            if (slotIndex < 0 || slotIndex >= MaxPlayers)
            {
                player = default;
                return false;
            }

            player = Players[slotIndex];
            return player.IsOccupied;
        }

        private int FindAssignmentSlot(PlayerRef player)
        {
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (!Players[i].IsOccupied)
                    return i;
            }

            return -1;
        }

        private PlayerRef FindLowestOccupiedPlayer()
        {
            for (int i = 0; i < MaxPlayers; i++)
            {
                LobbyPlayerData data = Players[i];
                if (data.IsOccupied)
                    return data.PlayerRef;
            }

            return PlayerRef.None;
        }

        private void IncrementStateVersion()
        {
            _stateVersion++;
        }

        private void EnsureRoomLeaderReady(PlayerRef roomLeader)
        {
            if (!roomLeader.IsRealPlayer)
                return;

            int slotIndex = FindSlot(roomLeader);
            if (slotIndex < 0)
                return;

            LobbyPlayerData data = Players[slotIndex];
            if (data.IsReady)
                return;

            data.IsReady = true;
            Players.Set(slotIndex, data);
        }

        private bool SetReadyState(PlayerRef player, bool isReady)
        {
            if (!HasStateAuthority || GameStarted)
                return false;

            int slotIndex = FindSlot(player);
            if (slotIndex < 0)
                return false;

            // The active Room Leader is always ready and has no ready toggle in the UI.
            if (player == RoomLeader)
                isReady = true;

            LobbyPlayerData data = Players[slotIndex];
            if ((isReady && data.IsReady) || (!isReady && !data.IsReady))
                return true;

            data.IsReady = isReady;
            Players.Set(slotIndex, data);
            IncrementStateVersion();
            NotifyStateChangedOnAuthority();
            Debug.Log($"[Lobby] Player {player} ready state: {isReady}.");
            return true;
        }

        private void NotifyStateChangedOnAuthority()
        {
            if (HasStateAuthority)
                StateChanged?.Invoke(this);
        }

        private void OnNetworkStateChanged()
        {
            if (!HasStateAuthority)
                StateChanged?.Invoke(this);
        }

        private static string NormalizePlayerName(string playerName, PlayerRef player)
        {
            string normalized = string.IsNullOrWhiteSpace(playerName)
                ? $"Người chơi {player}"
                : playerName.Trim();

            return normalized.Length <= 31
                ? normalized
                : normalized.Substring(0, 31);
        }
    }
}
