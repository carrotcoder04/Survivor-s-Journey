using System;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using Fusion.Photon.Realtime;
using Fusion.Sockets;
using UnityEngine;
using UnityEngine.SceneManagement;
using Localizations;

namespace Network.Photon
{
    /// <summary>
    /// Owns session start preparation and authoritative lobby object creation.
    /// </summary>
    public sealed partial class FusionLauncher
    {
        private bool StartSession(
            GameMode gameMode,
            string roomCode,
            string playerName,
            ushort serverPort,
            string photonRegion,
            byte[] connectionToken)
        {
            LastError = string.Empty;
            if (_isStarting || IsRunning)
                return FailStart("A network session is already running.");

            if (!ValidateConfiguredDependencies())
                return FailStart("FusionLauncher is not configured in the scene.");

            roomCode = NormalizeRoomCode(roomCode);
            if (!IsValidRoomCode(roomCode))
                return FailStart(Loc.Get("lobby.invalid_code"));

            _localPlayerName = NormalizePlayerName(playerName);
            _roomCode = roomCode;
            _isClientSession = gameMode == GameMode.Client;
            _isDedicatedServerSession = gameMode == GameMode.Server;
            _serverDisconnected = false;
            _gameplaySceneLoaded = false;
            _matchSceneTransitionStarted = false;
            _sessionFailurePublished = false;
            _gameplaySpawner = null;
            _suppressShutdownEvent = false;
            _consumedAdmissionNonces.Clear();
            _admittedUsers.Clear();
            _pendingAdmissions.Clear();
            _matchEndReported = false;
            MatchDirector.ClearObservedResult();
            _isStarting = true;
            _sessionId++;
            int currentSessionId = _sessionId;

            _sessionCancellation?.Cancel();
            _sessionCancellation?.Dispose();
            _sessionCancellation = new CancellationTokenSource();
            _inputCollector.Reset();
            _lobbyCoordinator.Clear();
            _lobbyCoordinator.Configure(runner);

            if (!PrepareRunner(out string runnerError))
            {
                _sessionCancellation?.Cancel();
                _sessionCancellation?.Dispose();
                _sessionCancellation = null;
                _lobbyCoordinator.Clear();
                _inputCollector.Reset();
                _isStarting = false;
                return FailStart(runnerError);
            }

            PublishStatus($"Đang vào phòng {roomCode}...");
            _ = StartSessionAsync(
                _activeRunner,
                gameMode,
                roomCode,
                serverPort,
                photonRegion,
                connectionToken,
                currentSessionId,
                _sessionCancellation.Token);
            return true;
        }

        private async Task StartSessionAsync(
            NetworkRunner sessionRunner,
            GameMode gameMode,
            string roomCode,
            ushort serverPort,
            string photonRegion,
            byte[] connectionToken,
            int currentSessionId,
            CancellationToken cancellationToken)
        {
            try
            {
                NetworkSceneInfo initialScene = CreateInitialSceneInfo();
                StartGameArgs startArguments = new StartGameArgs
                {
                    GameMode = gameMode,
                    SessionName = roomCode,
                    // One spare seat on the server: a player rejoining a full match may connect again before the
                    // server notices their old connection dropped (the old one is then kicked).
                    PlayerCount = gameMode == GameMode.Server ? _serverMaxPlayers + 1 : LobbyManager.MaxPlayers,
                    Scene = initialScene,
                    SceneManager = sceneManager,
                    ConnectionToken = gameMode == GameMode.Client ? connectionToken : null,
                    IsOpen = true,
                    IsVisible = true,
                    EnableClientSessionCreation = false,
                    CustomPhotonAppSettings = CreatePhotonSettingsForRegion(photonRegion)
                };

                if (gameMode == GameMode.Server)
                    startArguments.Address = NetAddress.Any(serverPort);

                StartGameResult result = await _sessionLifecycle.StartAsync(
                    sessionRunner,
                    startArguments,
                    cancellationToken);

                if (!IsCurrentSession(currentSessionId, sessionRunner))
                    return;

                if (!result.Ok)
                {
                    AbortSession(GetStartFailureMessage(result));
                    return;
                }

                _isStarting = false;
                LastError = string.Empty;
                if (gameMode == GameMode.Server && !SpawnLobbyManager(sessionRunner, out string lobbyError))
                {
                    AbortSession(lobbyError);
                    return;
                }

                SessionStarted?.Invoke(roomCode);
                Debug.Log($"[Fusion] Session '{roomCode}' started as {gameMode}.");
            }
            catch (OperationCanceledException)
            {
                // Cancellation is an expected result of an explicit Leave/Shutdown.
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (IsCurrentSession(currentSessionId, sessionRunner))
                    AbortSession(Loc.Get("net.start_failed"));
            }
        }

        private bool PrepareRunner(out string error)
        {
            if (runner == null)
            {
                error = "NetworkRunner is not assigned on FusionLauncher.";
                return false;
            }

            if (sceneManager == null)
            {
                error = "NetworkSceneManagerDefault is not assigned on FusionLauncher.";
                return false;
            }

            _activeRunner = runner;
            _activeRunner.ProvideInput = !_isDedicatedServerSession;
            if (!_callbacksRegistered)
            {
                _activeRunner.AddCallbacks(this);
                _callbacksRegistered = true;
            }

            error = string.Empty;
            return true;
        }

        private NetworkSceneInfo CreateInitialSceneInfo()
        {
            NetworkSceneInfo sceneInfo = new NetworkSceneInfo();
            int buildIndex = SceneManager.GetActiveScene().buildIndex;
            if (buildIndex < 0)
                throw new InvalidOperationException("The active scene is not present in Build Settings.");

            sceneInfo.AddSceneRef(SceneRef.FromIndex(buildIndex));
            return sceneInfo;
        }

        private bool SpawnLobbyManager(NetworkRunner sessionRunner, out string error)
        {
            if (sessionRunner == null || sessionRunner != _activeRunner || !sessionRunner.IsServer)
            {
                error = "LobbyManager can only be spawned by the dedicated server.";
                return false;
            }

            if (lobbyManagerPrefab == null)
            {
                error = "LobbyManager prefab is not assigned on FusionLauncher.";
                return false;
            }

            if (_lobbyCoordinator.Manager != null)
            {
                error = string.Empty;
                return true;
            }

            NetworkObject lobbyObject = sessionRunner.Spawn(
                lobbyManagerPrefab,
                Vector3.zero,
                Quaternion.identity,
                null,
                null,
                NetworkSpawnFlags.DontDestroyOnLoad);
            if (lobbyObject == null)
            {
                error = "Fusion failed to spawn the LobbyManager network object.";
                return false;
            }

            LobbyManager manager = lobbyObject.GetComponent<LobbyManager>();
            if (manager == null)
            {
                error = "LobbyManager prefab is missing the LobbyManager component.";
                return false;
            }

            manager.ConfigureRules(_serverMinPlayers);
            RegisterLobbyManager(manager);
            if (!_lobbyCoordinator.Reconcile(out error))
                return false;

            SyncAdmittedUsersFromLobby();
            return true;
        }
    }
}
