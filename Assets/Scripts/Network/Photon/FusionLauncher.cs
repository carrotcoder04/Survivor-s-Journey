using System;
using System.Collections.Generic;
using System.Threading;
using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Composition root for the configured Fusion session services.
    /// Runner and scene manager references must be assigned in the scene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class FusionLauncher : MonoBehaviour
    {
        [Header("Configured Fusion Dependencies")]
        [SerializeField] private NetworkRunner runner;
        [SerializeField] private NetworkSceneManagerDefault sceneManager;
        [SerializeField] private NetworkObject lobbyManagerPrefab;

        [Header("Network Scenes")]
        [SerializeField] private string loadingSceneName = "Loading";
        [SerializeField] private string gameplaySceneName = "Multiplayer";
        [SerializeField] private string mainMenuSceneName = "Home";

        private static FusionLauncher _active;

        private readonly FusionSessionLifecycle _sessionLifecycle = new FusionSessionLifecycle();
        private readonly FusionLobbyCoordinator _lobbyCoordinator = new FusionLobbyCoordinator();
        private FusionSceneTransition _sceneTransition;
        private FusionInputCollector _inputCollector;
        private CancellationTokenSource _sessionCancellation;
        private NetworkRunner _activeRunner;
        private GamePlayerSpawner _gameplaySpawner;
        private string _localPlayerName;
        private string _roomCode;
        private string _serverSessionId;
        private int _serverJoinTicketLifetimeSeconds = 300;
        private DedicatedServerTicketSigningKey[] _serverTicketSigningKeys = Array.Empty<DedicatedServerTicketSigningKey>();
        private readonly HashSet<string> _consumedAdmissionNonces = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _connectedUserIds = new HashSet<string>(StringComparer.Ordinal);
        private int _sessionId;
        private bool _callbacksRegistered;
        private bool _isStarting;
        private bool _isClientSession;
        private bool _isDedicatedServerSession;
        private bool _serverDisconnected;
        private bool _gameplaySceneLoaded;
        private bool _matchSceneTransitionStarted;
        private bool _sessionFailurePublished;
        private bool _suppressShutdownEvent;

        public static FusionLauncher Active => _active;

        public event Action<string> SessionStarted;
        public event Action<string> SessionFailed;
        public event Action<string> SessionClosed;
        public event Action<LobbyManager> LobbyManagerAvailable;
        public event Action AuthoritativeMatchStarted;
        public event Action<PlayerRef> ServerPlayerJoined;
        public event Action ServerBecameEmpty;

        public bool IsRunning => _activeRunner != null && _activeRunner.IsRunning;
        public bool IsDedicatedServerSession => _isDedicatedServerSession;
        public string LastError { get; private set; }
        public LobbyManager LobbyManager => _lobbyCoordinator.Manager;

        private void Awake()
        {
            if (_active != null && _active != this)
            {
                Destroy(gameObject);
                return;
            }

            _active = this;
            _inputCollector = new FusionInputCollector();
            _sceneTransition = new FusionSceneTransition(loadingSceneName, gameplaySceneName);
            DontDestroyOnLoad(gameObject);
            EnsureRuntimeLaunchers();
            ValidateConfiguredDependencies();
        }

        private void Update()
        {
            if (IsRunning && !_isDedicatedServerSession)
                _inputCollector.CaptureFrameInput();
        }

        private void OnDestroy()
        {
            if (_active != this)
                return;

            _sessionCancellation?.Cancel();
            if (_activeRunner != null && _activeRunner.IsRunning)
                _activeRunner.Shutdown();

            _active = null;
        }

        public bool StartDedicatedServer(
            string roomCode,
            ushort port,
            string photonRegion,
            IReadOnlyList<DedicatedServerTicketSigningKey> ticketSigningKeys,
            string serverSessionId,
            int joinTicketLifetimeSeconds)
        {
            _serverTicketSigningKeys = ticketSigningKeys == null
                ? Array.Empty<DedicatedServerTicketSigningKey>()
                : new List<DedicatedServerTicketSigningKey>(ticketSigningKeys).ToArray();
            _serverSessionId = serverSessionId ?? string.Empty;
            _serverJoinTicketLifetimeSeconds = Math.Max(30, joinTicketLifetimeSeconds);
            return StartSession(GameMode.Server, roomCode, string.Empty, port, photonRegion, null);
        }

        public bool JoinDedicatedRoom(
            string roomCode,
            string photonRegion,
            string joinTicket)
        {
            byte[] connectionToken = ClientSessionConnectionToken.Create(joinTicket);
            return StartSession(GameMode.Client, roomCode, string.Empty, 0, photonRegion, connectionToken);
        }

        internal bool TryResolvePlayerAdmission(PlayerRef player, out RoomJoinTicketClaims claims)
        {
            claims = null;
            if (_activeRunner == null || !_activeRunner.IsServer)
                return false;

            return ServerConnectionTicketValidator.TryValidate(
                _activeRunner.GetPlayerConnectionToken(player),
                _roomCode,
                _serverSessionId,
                _serverTicketSigningKeys,
                _serverJoinTicketLifetimeSeconds,
                out claims);
        }

        public bool RequestMatchStart()
        {
            LastError = string.Empty;

            if (!IsRunning || _activeRunner == null || _lobbyCoordinator.Manager == null)
                return FailStart("The lobby is not available.");

            if (!_lobbyCoordinator.Manager.RequestStartMatch())
                return FailStart("Only the current Room Leader can request the match start.");

            return true;
        }

        private void HandleAuthoritativeMatchStarted(LobbyManager manager)
        {
            if (manager == null || manager != _lobbyCoordinator.Manager || _matchSceneTransitionStarted)
                return;

            if (!_sceneTransition.Validate(out string sceneError))
            {
                AbortSession(sceneError);
                return;
            }

            _activeRunner.SessionInfo.IsOpen = false;
            _activeRunner.SessionInfo.IsVisible = false;
            _gameplaySceneLoaded = false;
            _matchSceneTransitionStarted = true;
            _gameplaySpawner = null;

            AuthoritativeMatchStarted?.Invoke();

            if (!_sceneTransition.TryLoadLoading(_activeRunner, out string transitionError))
            {
                AbortSession(transitionError);
                return;
            }

            Debug.Log($"[SCENE] Dedicated server requested loading scene '{loadingSceneName}'.");
        }

        public void Shutdown()
        {
            LastError = string.Empty;
            _ = ShutdownAsync();
        }

        public void RegisterLobbyManager(LobbyManager manager)
        {
            if (manager == null || manager.Runner != _activeRunner)
                return;

            if (_lobbyCoordinator.Manager == manager)
                return;

            UnregisterLobbyManager();
            _lobbyCoordinator.Bind(manager);
            if (manager.HasStateAuthority)
                manager.MatchStarted += HandleAuthoritativeMatchStarted;

            LobbyManagerAvailable?.Invoke(manager);
        }

        private void UnregisterLobbyManager()
        {
            LobbyManager currentManager = _lobbyCoordinator.Manager;
            if (currentManager != null)
                currentManager.MatchStarted -= HandleAuthoritativeMatchStarted;
        }

        private void EnsureRuntimeLaunchers()
        {
            if (GetComponent<ClientLauncher>() == null)
                gameObject.AddComponent<ClientLauncher>();

            if (DedicatedServerLaunchOptions.IsDedicatedServerProcess
                && GetComponent<DedicatedServerBootstrap>() == null)
            {
                gameObject.AddComponent<DedicatedServerBootstrap>();
            }

            if (!DedicatedServerLaunchOptions.IsDedicatedServerProcess
                && GetComponent<LocalPlayerIdentityProvider>() == null)
            {
                gameObject.AddComponent<LocalPlayerIdentityProvider>();
            }

            if (!DedicatedServerLaunchOptions.IsDedicatedServerProcess
                && GetComponent<RoomApiClient>() == null)
            {
                gameObject.AddComponent<RoomApiClient>();
            }
        }

        public void RegisterGameplaySpawner(GamePlayerSpawner spawner)
        {
            if (spawner == null || spawner.Runner != _activeRunner)
                return;

            _gameplaySpawner = spawner;
            if (_gameplaySceneLoaded)
                TrySpawnGameplayPlayers();
        }

        public void ReportGameplayDependencyFailure(GamePlayerSpawner spawner, string message)
        {
            if (spawner == null || spawner.Runner != _activeRunner || !_matchSceneTransitionStarted)
                return;

            AbortSession($"Gameplay dependency error: {message}");
        }

    }
}
