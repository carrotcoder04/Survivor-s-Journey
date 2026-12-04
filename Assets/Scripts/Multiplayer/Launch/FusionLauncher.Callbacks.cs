using System;
using System.Collections.Generic;
using Fusion;
using Fusion.Sockets;
using Localizations;

namespace Network.Photon
{
    /// <summary>
    /// Adapts Fusion callbacks to the small session services owned by FusionLauncher.
    /// </summary>
    public sealed partial class FusionLauncher : INetworkRunnerCallbacks
    {
        void INetworkRunnerCallbacks.OnPlayerJoined(NetworkRunner callbackRunner, PlayerRef player)
        {
            if (callbackRunner != _activeRunner || !callbackRunner.IsServer)
                return;

            // Fusion can report an initial client join before the spawned lobby
            // object has delivered Spawned(). Reconcile() handles that player
            // once the authoritative LobbyManager registers.
            if (_lobbyCoordinator.Manager == null)
                return;

            if (!_lobbyCoordinator.HandlePlayerJoined(player, out string error))
            {
                // Full and in-game lobbies disconnect the joining player inside the coordinator.
                // The player is never recorded as admitted, so their user id stays free.
                ReleasePendingAdmission(player);
                UnityEngine.Debug.LogWarning($"[SERVER] Rejected lobby player {player}: {error}");
                return;
            }

            SyncAdmittedUsersFromLobby();
            ServerPlayerJoined?.Invoke(player);
        }

        void INetworkRunnerCallbacks.OnPlayerLeft(NetworkRunner callbackRunner, PlayerRef player)
        {
            if (callbackRunner != _activeRunner || !callbackRunner.IsServer)
                return;

            _lobbyCoordinator.HandlePlayerLeft(player);
            ReleasePendingAdmission(player);
            SyncAdmittedUsersFromLobby();
            // Mid-match the slots of disconnected players are kept: the room is empty when nobody is connected.
            if (_lobbyCoordinator.Manager != null && _lobbyCoordinator.Manager.CountConnectedPlayers() == 0)
                ServerBecameEmpty?.Invoke();
        }

        /// <summary>
        /// Rebuilds the admitted-user map from authoritative lobby slots and publishes it when it changes.
        /// A user is "admitted" only while they occupy a slot, so leaving or being rejected frees the id.
        /// </summary>
        private void SyncAdmittedUsersFromLobby()
        {
            LobbyManager manager = _lobbyCoordinator.Manager;
            if (_activeRunner == null || !_activeRunner.IsServer || manager == null)
                return;

            Dictionary<PlayerRef, string> current = new Dictionary<PlayerRef, string>();
            for (int slot = 0; slot < LobbyManager.MaxPlayers; slot++)
            {
                // Disconnected players are not in the room right now (the backend sees them as offline).
                if (!manager.TryGetPlayer(slot, out LobbyPlayerData data) || data.IsDisconnected)
                    continue;

                if (_admittedUsers.TryGetValue(data.PlayerRef, out string knownUser))
                {
                    current[data.PlayerRef] = knownUser;
                }
                else if (TryResolvePlayerAdmission(data.PlayerRef, out RoomJoinTicketClaims claims))
                {
                    current[data.PlayerRef] = claims.userId;
                    _pendingAdmissions.Remove(claims.userId);
                }
            }

            bool changed = current.Count != _admittedUsers.Count;
            if (!changed)
            {
                foreach (KeyValuePair<PlayerRef, string> entry in current)
                {
                    if (!_admittedUsers.TryGetValue(entry.Key, out string previous) || previous != entry.Value)
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (!changed)
                return;

            _admittedUsers.Clear();
            foreach (KeyValuePair<PlayerRef, string> entry in current)
                _admittedUsers[entry.Key] = entry.Value;

            ServerPlayersChanged?.Invoke(new List<string>(_admittedUsers.Values));
        }

        private void ReleasePendingAdmission(PlayerRef player)
        {
            if (TryResolvePlayerAdmission(player, out RoomJoinTicketClaims claims))
                _pendingAdmissions.Remove(claims.userId);
        }

        void INetworkRunnerCallbacks.OnInput(NetworkRunner callbackRunner, NetworkInput input)
        {
            if (callbackRunner != _activeRunner
                || !callbackRunner.ProvideInput
                || callbackRunner.IsServer)
                return;

            input.Set(_inputCollector.Collect());
        }

        void INetworkRunnerCallbacks.OnShutdown(NetworkRunner callbackRunner, ShutdownReason shutdownReason)
        {
            HandleRunnerShutdown(callbackRunner, shutdownReason);
        }

        void INetworkRunnerCallbacks.OnConnectedToServer(NetworkRunner callbackRunner)
        {
            if (callbackRunner == _activeRunner)
                UnityEngine.Debug.Log("[Session] Connected to Fusion server.");
        }

        void INetworkRunnerCallbacks.OnDisconnectedFromServer(
            NetworkRunner callbackRunner,
            NetDisconnectReason reason)
        {
            if (callbackRunner != _activeRunner)
                return;

            UnityEngine.Debug.LogWarning($"[Session] Disconnected from server: {reason}.");
            if (!_isClientSession)
                return;

            // Dropped out of a match that is still going: Home asks the backend for a ticket back in.
            if (IsClientInRunningMatch())
                PendingRejoin = true;

            // Fusion does not always shut the client runner down by itself after a server disconnect
            // (observed with NetDisconnectReason.Timeout when the server process exits). Shut it down
            // explicitly so the player always returns to Home instead of staying on a frozen scene.
            _serverDisconnected = true;
            _ = ShutdownAsync();
        }

        void INetworkRunnerCallbacks.OnConnectFailed(
            NetworkRunner callbackRunner,
            NetAddress remoteAddress,
            NetConnectFailedReason reason)
        {
            if (callbackRunner != _activeRunner)
                return;

            LastError = Loc.Get("net.connect_failed_reason", reason);
            UnityEngine.Debug.LogError($"[Session] Connect failed to {remoteAddress}: {reason}.");
        }

        void INetworkRunnerCallbacks.OnSceneLoadDone(NetworkRunner callbackRunner)
        {
            if (callbackRunner != _activeRunner || !callbackRunner.IsServer)
                return;

            // StartGame also reports completion for the initial Home scene.
            // That load is not part of the match transition and must not be
            // interpreted as a missing gameplay scene.
            if (!_matchSceneTransitionStarted)
                return;

            if (_sceneTransition.IsLoadingSceneActive)
            {
                if (!_sceneTransition.TryLoadGameplay(callbackRunner, out string sceneError))
                    AbortSession(sceneError);
                return;
            }

            if (!_sceneTransition.IsGameplaySceneActive)
            {
                AbortSession("Fusion completed a scene load that is not part of the match flow.");
                return;
            }

            _gameplaySceneLoaded = true;
            if (_gameplaySpawner == null)
            {
                AbortSession("Gameplay scene is missing GamePlayerSpawner.");
                return;
            }

            TrySpawnGameplayPlayers();
        }

        void INetworkRunnerCallbacks.OnSceneLoadStart(NetworkRunner callbackRunner)
        {
            if (callbackRunner != _activeRunner)
                return;

            if (!_matchSceneTransitionStarted)
                return;

            _gameplaySceneLoaded = false;
            _gameplaySpawner = null;
        }

        private void TrySpawnGameplayPlayers()
        {
            if (!_gameplaySceneLoaded || _activeRunner == null || !_activeRunner.IsServer)
                return;

            if (!_gameplaySpawner.IsReady)
            {
                AbortSession($"GamePlayerSpawner is not ready: {_gameplaySpawner.ReadinessError}");
                return;
            }

            if (_lobbyCoordinator.Manager == null)
            {
                AbortSession("Gameplay scene loaded before LobbyManager registration completed.");
                return;
            }

            if (!_gameplaySpawner.SpawnPlayers(_lobbyCoordinator.Manager, out string spawnError))
                AbortSession($"Player spawn failed: {spawnError}");
        }

        void INetworkRunnerCallbacks.OnInputMissing(NetworkRunner callbackRunner, PlayerRef player, NetworkInput input)
        {
        }

        void INetworkRunnerCallbacks.OnObjectEnterAOI(NetworkRunner callbackRunner, NetworkObject obj, PlayerRef player)
        {
        }

        void INetworkRunnerCallbacks.OnObjectExitAOI(NetworkRunner callbackRunner, NetworkObject obj, PlayerRef player)
        {
        }

        void INetworkRunnerCallbacks.OnConnectRequest(
            NetworkRunner callbackRunner,
            NetworkRunnerCallbackArgs.ConnectRequest request,
            byte[] token)
        {
            if (callbackRunner != _activeRunner || !callbackRunner.IsServer)
                return;

            if (!ServerConnectionTicketValidator.TryValidate(
                    token,
                    _roomCode,
                    _serverSessionId,
                    _serverTicketSecret,
                    _serverJoinTicketLifetimeSeconds,
                    out RoomJoinTicketClaims claims))
            {
                RefuseConnection(request, "invalid room admission ticket");
                return;
            }

            string refusal = GetAdmissionRefusal(claims.userId);
            if (refusal != null)
            {
                RefuseConnection(request, refusal);
                return;
            }

            // The nonce is consumed only for tickets that are actually accepted.
            if (!_consumedAdmissionNonces.Add(claims.nonce))
            {
                RefuseConnection(request, "admission ticket was already used");
                return;
            }

            _pendingAdmissions[claims.userId] = UnityEngine.Time.realtimeSinceStartup + PendingAdmissionSeconds;
            UnityEngine.Debug.Log($"[SERVER] Accepted connection request for authenticated user {claims.userId}.");
            request.Accept();
        }

        private const float PendingAdmissionSeconds = 30f;

        /// <summary>
        /// Server-side admission rules, re-checked even though the backend already checked capacity:
        /// no duplicate user, no join after match start, and no more than MaxPlayers seats.
        /// </summary>
        private string GetAdmissionRefusal(string userId)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            List<string> expired = null;
            foreach (KeyValuePair<string, float> pending in _pendingAdmissions)
            {
                if (pending.Value <= now)
                {
                    if (expired == null)
                        expired = new List<string>();
                    expired.Add(pending.Key);
                }
            }

            if (expired != null)
            {
                foreach (string user in expired)
                    _pendingAdmissions.Remove(user);
            }

            LobbyManager manager = _lobbyCoordinator.Manager;
            if (manager != null && manager.GameStarted)
            {
                // Only players of this match may come back (rejoin). A newer connection replaces an older one
                // that has dropped without the server noticing yet.
                return int.TryParse(userId, out int characterId) && manager.FindSlotByCharacterId(characterId) >= 0
                    ? null
                    : "the match has already started";
            }

            if (_admittedUsers.ContainsValue(userId) || _pendingAdmissions.ContainsKey(userId))
                return "the user is already connected";

            int occupiedSeats = _admittedUsers.Count + _pendingAdmissions.Count;
            if (occupiedSeats >= _serverMaxPlayers)
                return "the room is full";

            return null;
        }

        private static void RefuseConnection(NetworkRunnerCallbackArgs.ConnectRequest request, string reason)
        {
            UnityEngine.Debug.LogWarning($"[SERVER] Rejected connection request from {request.RemoteAddress}: {reason}.");
            request.Refuse();
        }

        void INetworkRunnerCallbacks.OnSessionListUpdated(
            NetworkRunner callbackRunner,
            List<SessionInfo> sessionList)
        {
        }

        void INetworkRunnerCallbacks.OnCustomAuthenticationResponse(
            NetworkRunner callbackRunner,
            Dictionary<string, object> data)
        {
        }

        void INetworkRunnerCallbacks.OnHostMigration(
            NetworkRunner callbackRunner,
            HostMigrationToken hostMigrationToken)
        {
        }

        void INetworkRunnerCallbacks.OnReliableDataReceived(
            NetworkRunner callbackRunner,
            PlayerRef player,
            ReliableKey key,
            ReadOnlySpan<byte> data)
        {
        }

        void INetworkRunnerCallbacks.OnReliableDataProgress(
            NetworkRunner callbackRunner,
            PlayerRef player,
            ReliableKey key,
            float progress)
        {
        }
    }
}
