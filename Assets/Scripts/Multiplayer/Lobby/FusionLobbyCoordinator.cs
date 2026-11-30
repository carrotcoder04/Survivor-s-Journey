using Fusion;

namespace Network.Photon
{
    /// <summary>
    /// Coordinates authoritative lobby registration without discovering scene objects.
    /// </summary>
    public sealed class FusionLobbyCoordinator
    {
        private NetworkRunner _runner;

        public LobbyManager Manager { get; private set; }

        public void Configure(NetworkRunner runner)
        {
            _runner = runner;
        }

        public void Bind(LobbyManager manager)
        {
            Manager = manager;
        }

        public void Clear()
        {
            Manager = null;
            _runner = null;
        }

        public bool Reconcile(out string error)
        {
            if (!CanWriteLobby(out error))
                return false;

            foreach (PlayerRef player in _runner.ActivePlayers)
            {
                if (Manager.FindSlot(player) >= 0)
                    continue;

                // A full or already-started lobby rejects only that player.
                // It must not make the authoritative dedicated server fail.
                AssignPlayer(player, out _);
            }

            error = string.Empty;
            return true;
        }

        public bool HandlePlayerJoined(PlayerRef player, out string error)
        {
            if (!CanWriteLobby(out error))
                return false;

            return AssignPlayer(player, out error);
        }

        public void HandlePlayerLeft(PlayerRef player)
        {
            if (_runner == null || !_runner.IsServer || Manager == null)
                return;

            // Mid-match the character stays (standing still, ignored by enemies) and the slot is kept,
            // so the player can rejoin with a new ticket and take it back.
            if (Manager.GameStarted)
            {
                if (!Manager.MarkDisconnected(player))
                    return; // Already replaced by a newer connection of the same player.

                NetworkObject character = _runner.GetPlayerObject(player);
                if (character != null && character.InputAuthority == player)
                {
                    PlayerProgression progression = character.GetComponentInChildren<PlayerProgression>(true);
                    if (progression != null)
                        progression.IsDisconnected = true;
                    character.RemoveInputAuthority();
                }

                _runner.SetPlayerObject(player, null);
                return;
            }

            NetworkObject playerObject = _runner.GetPlayerObject(player);
            if (playerObject != null)
                _runner.Despawn(playerObject);

            Manager.RemovePlayer(player);
        }

        private bool AssignPlayer(PlayerRef player, out string error)
        {
            ResolvePlayer(player, out string name, out int characterId, out byte characterClass);
            if (Manager.GameStarted)
            {
                if (TryRejoin(player, characterId, out error))
                    return true;

                _runner.Disconnect(player);
                return false;
            }

            if (Manager.AssignSlot(player, name, characterId, characterClass))
            {
                error = string.Empty;
                return true;
            }

            _runner.Disconnect(player);
            error = $"No free lobby slot is available for player {player}.";
            return false;
        }

        /// <summary>
        /// A player of this match comes back on a new connection: their slot and their character move to it.
        /// If the old connection is still there (it dropped but the server has not noticed yet) it is kicked.
        /// Before the characters spawn (loading scene) only the slot moves; the spawner then uses the new player.
        /// </summary>
        private bool TryRejoin(PlayerRef player, int characterId, out string error)
        {
            int slot = Manager.FindSlotByCharacterId(characterId);
            if (slot < 0 || !Manager.TryGetPlayer(slot, out LobbyPlayerData data))
            {
                error = $"Player {player} (character {characterId}) joined after the match started.";
                return false;
            }

            PlayerRef previous = data.PlayerRef;
            NetworkObject character = null;
            PlayerProgression progression = PlayerProgression.FindByCharacterId(characterId);
            if (progression != null)
                character = progression.Object;
            else if (!data.IsDisconnected && previous.IsRealPlayer)
                character = _runner.GetPlayerObject(previous);

            if (!data.IsDisconnected && previous.IsRealPlayer && previous != player)
            {
                _runner.SetPlayerObject(previous, null);
                _runner.Disconnect(previous);
            }

            Manager.ReconnectSlot(slot, player);
            if (character != null)
            {
                character.AssignInputAuthority(player);
                _runner.SetPlayerObject(player, character);
                if (progression == null)
                    progression = character.GetComponentInChildren<PlayerProgression>(true);
                if (progression != null)
                    progression.IsDisconnected = false;
            }

            UnityEngine.Debug.Log($"[LOBBY] Character {characterId} rejoined the match as {player}.");
            error = string.Empty;
            return true;
        }

        private bool CanWriteLobby(out string error)
        {
            if (_runner == null || !_runner.IsRunning || !_runner.IsServer)
            {
                error = "The lobby coordinator has no running dedicated server runner.";
                return false;
            }

            if (Manager == null)
            {
                error = "LobbyManager is not registered for the active session.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        /// <summary>Name, CharacterId and class come from the join ticket the backend signed.</summary>
        private static void ResolvePlayer(PlayerRef player, out string name, out int characterId, out byte characterClass)
        {
            if (FusionLauncher.Active != null
                && FusionLauncher.Active.TryResolvePlayerAdmission(player, out RoomJoinTicketClaims claims))
            {
                name = claims.displayName;
                int.TryParse(claims.userId, out characterId);
                characterClass = claims.characterClass;
                return;
            }

            name = $"Người chơi {player}";
            characterId = 0;
            characterClass = 0;
        }
    }
}
