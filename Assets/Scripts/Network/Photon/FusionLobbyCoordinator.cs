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

            NetworkObject playerObject = _runner.GetPlayerObject(player);
            if (playerObject != null)
                _runner.Despawn(playerObject);

            Manager.RemovePlayer(player);
        }

        private bool AssignPlayer(PlayerRef player, out string error)
        {
            if (Manager.GameStarted)
            {
                _runner.Disconnect(player);
                error = $"Player {player} joined after the match started.";
                return false;
            }

            ResolvePlayer(player, out string name, out int characterId, out byte characterClass);
            if (Manager.AssignSlot(player, name, characterId, characterClass))
            {
                error = string.Empty;
                return true;
            }

            _runner.Disconnect(player);
            error = $"No free lobby slot is available for player {player}.";
            return false;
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
