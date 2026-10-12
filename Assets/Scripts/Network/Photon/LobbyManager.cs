using System;
using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Owns authoritative dedicated-server lobby state. Only StateAuthority writes it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyManager : NetworkBehaviour
    {
        public const int MaxPlayers = 4;
        public const int MinimumPlayersToStart = 2;

        [Networked, Capacity(MaxPlayers)]
        public NetworkArray<LobbyPlayerData> Players => default;

        [Networked]
        public NetworkBool GameStarted { get; private set; }

        [Networked, OnChangedRender(nameof(OnNetworkStateChanged))]
        public PlayerRef RoomLeader { get; private set; }

        [Networked, OnChangedRender(nameof(OnNetworkStateChanged))]
        private int _stateVersion { get; set; }

        public event Action<LobbyManager> StateChanged;
        public event Action<LobbyManager> MatchStarted;

        public int RequiredPlayersToStart => MinimumPlayersToStart;

        private void OnDestroy()
        {
            StateChanged = null;
            MatchStarted = null;
        }

        public override void Spawned()
        {
            FusionLauncher.Active?.RegisterLobbyManager(this);
        }

        public bool AssignSlot(PlayerRef player, string playerName, int characterId = 0)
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
                CharacterId = characterId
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
            if (Runner == null || GameStarted || !IsLocalRoomLeader())
                return false;

            RPC_RequestStartMatch();
            return true;
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_SetReady(bool isReady, RpcInfo info = default)
        {
            SetReadyState(info.Source, isReady);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestStartMatch(RpcInfo info = default)
        {
            if (!TryStartMatch(info.Source))
                Debug.LogWarning($"[LOBBY] Rejected start request from {info.Source}.");
        }

        private bool TryStartMatch(PlayerRef requestingPlayer)
        {
            if (!HasStateAuthority || Runner == null || !Runner.IsServer || GameStarted)
                return false;

            if (requestingPlayer != RoomLeader || FindSlot(requestingPlayer) < 0)
                return false;

            if (!AreAllPlayersReady())
                return false;

            GameStarted = true;
            IncrementStateVersion();
            NotifyStateChangedOnAuthority();
            Debug.Log($"[LOBBY] Match start accepted from RoomLeader {requestingPlayer}.");
            MatchStarted?.Invoke(this);
            return true;
        }

        public int FindSlot(PlayerRef player)
        {
            for (int i = 0; i < MaxPlayers; i++)
            {
                LobbyPlayerData data = Players[i];
                if (data.IsOccupied && data.PlayerRef == player)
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
                ? $"Player {player}"
                : playerName.Trim();

            return normalized.Length <= 31
                ? normalized
                : normalized.Substring(0, 31);
        }
    }
}
