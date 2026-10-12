using System;
using System.Collections.Generic;
using Fusion;
using Fusion.Sockets;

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
                // Full and in-game lobbies disconnect the joining player inside
                // the coordinator. Keep the authoritative room alive.
                UnityEngine.Debug.LogWarning($"[SERVER] Rejected lobby player {player}: {error}");
                return;
            }

            ServerPlayerJoined?.Invoke(player);
        }

        void INetworkRunnerCallbacks.OnPlayerLeft(NetworkRunner callbackRunner, PlayerRef player)
        {
            if (callbackRunner != _activeRunner || !callbackRunner.IsServer)
                return;

            _lobbyCoordinator.HandlePlayerLeft(player);
            if (_lobbyCoordinator.Manager != null && _lobbyCoordinator.Manager.CountPlayers() == 0)
                ServerBecameEmpty?.Invoke();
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

            if (_isClientSession && reason == NetDisconnectReason.ByRemote)
                _serverDisconnected = true;

            UnityEngine.Debug.LogWarning($"[Session] Disconnected from server: {reason}.");
        }

        void INetworkRunnerCallbacks.OnConnectFailed(
            NetworkRunner callbackRunner,
            NetAddress remoteAddress,
            NetConnectFailedReason reason)
        {
            if (callbackRunner != _activeRunner)
                return;

            LastError = $"Connection failed: {reason}.";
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
                    _serverTicketSigningKeys,
                    _serverJoinTicketLifetimeSeconds,
                    out RoomJoinTicketClaims claims)
                || !_consumedAdmissionNonces.Add(claims.nonce)
                || !_connectedUserIds.Add(claims.userId))
            {
                UnityEngine.Debug.LogWarning(
                    $"[SERVER] Rejected connection request from {request.RemoteAddress}: invalid room admission ticket.");
                request.Refuse();
                return;
            }

            UnityEngine.Debug.Log($"[SERVER] Accepted connection request for authenticated user {claims.userId}.");
            request.Accept();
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
