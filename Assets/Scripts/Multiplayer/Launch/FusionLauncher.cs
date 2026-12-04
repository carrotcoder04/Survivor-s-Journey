using System;
using System.Collections.Generic;
using System.Threading;
using Fusion;
using UnityEngine;
using Localizations;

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
        private string _serverTicketSecret = string.Empty;
        private int _serverMinPlayers = 1;
        private readonly HashSet<string> _consumedAdmissionNonces = new HashSet<string>(StringComparer.Ordinal);
        // Users admitted into a lobby slot, keyed by their Fusion player. Removed when the player leaves,
        // so the same user can reconnect under the normal admission rules.
        private readonly Dictionary<PlayerRef, string> _admittedUsers = new Dictionary<PlayerRef, string>();
        // Users whose connect request was accepted but who have not joined yet (realtime expiry).
        private readonly Dictionary<string, float> _pendingAdmissions = new Dictionary<string, float>(StringComparer.Ordinal);
        private int _serverMaxPlayers = LobbyManager.MaxPlayers;
        private bool _matchEndReported;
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
        public event Action<string, MatchEndReport> AuthoritativeMatchEnded;
        public event Action<PlayerRef> ServerPlayerJoined;
        public event Action<IReadOnlyList<string>> ServerPlayersChanged;
        public event Action ServerBecameEmpty;

        /// <summary>
        /// Message to show on the Home screen after a session ended and the menu was reloaded.
        /// </summary>
        public static string PendingMenuMessage { get; set; }

        /// <summary>
        /// Set when this client lost the connection in the middle of a match. Home then asks the backend for a
        /// ticket back into that match (<see cref="NetworkManager.RejoinMatch"/>) and joins it right away.
        /// </summary>
        public static bool PendingRejoin { get; set; }

        /// <summary>Client: inside a match that has not reached its result yet.</summary>
        private bool IsClientInRunningMatch()
        {
            MatchDirector director = MatchDirector.Active;
            return _isClientSession
                && director != null
                && director.Object != null
                && director.Object.IsValid
                && !director.IsFinished
                && !MatchDirector.LastObservedResult.HasValue;
        }

        public bool IsRunning => _activeRunner != null && _activeRunner.IsRunning;
        public bool IsDedicatedServerSession => _isDedicatedServerSession;
        public string LastError { get; private set; }
        public LobbyManager LobbyManager => _lobbyCoordinator.Manager;
        public NetworkRunner ActiveRunner => _activeRunner;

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

        /// <summary>
        /// Starts the authoritative room the backend assigned. serverSessionId is the backend MatchId;
        /// ticketSecret verifies the join tickets the backend issues for this room only.
        /// </summary>
        public bool StartDedicatedServer(
            string roomCode,
            ushort port,
            string photonRegion,
            string ticketSecret,
            string serverSessionId,
            int joinTicketLifetimeSeconds,
            int maxPlayers,
            int minPlayersToStart)
        {
            _serverMaxPlayers = Mathf.Clamp(maxPlayers, 1, LobbyManager.MaxPlayers);
            _serverMinPlayers = Mathf.Clamp(minPlayersToStart, 1, _serverMaxPlayers);
            _serverTicketSecret = ticketSecret ?? string.Empty;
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
                _serverTicketSecret,
                _serverJoinTicketLifetimeSeconds,
                out claims);
        }

        /// <summary>
        /// Server-side lookup of the backend user id behind a Fusion player (from the verified join ticket).
        /// </summary>
        public bool TryGetAdmittedUserId(PlayerRef player, out string userId)
        {
            return _admittedUsers.TryGetValue(player, out userId);
        }

        public bool RequestMatchStart()
        {
            LastError = string.Empty;

            LobbyManager manager = _lobbyCoordinator.Manager;
            if (!IsRunning || _activeRunner == null || manager == null)
                return FailStart(Loc.Get("net.lobby_unavailable"));

            LobbyStartBlocker blocker = manager.GetStartBlocker(_activeRunner.LocalPlayer);
            if (blocker != LobbyStartBlocker.None)
                return FailStart(LobbyManager.DescribeStartBlocker(blocker));

            manager.RequestStartMatch();
            return true;
        }

        /// <summary>
        /// Called once by authoritative gameplay (MatchDirector) when the result is final.
        /// Repeated calls are ignored so the backend receives exactly one "ended" report.
        /// </summary>
        public void ReportAuthoritativeMatchEnded(string reason, MatchEndReport report)
        {
            if (!_isDedicatedServerSession || _matchEndReported)
                return;

            _matchEndReported = true;
            AuthoritativeMatchEnded?.Invoke(reason, report);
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

            // The session stays open so players of this match can rejoin after a drop; admission (join ticket +
            // GetAdmissionRefusal) keeps everybody else out once the match started.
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

            // The bootstrap must outlive this object (the runner destroys it on shutdown).
            if (DedicatedServerLaunchOptions.IsDedicatedServerProcess)
                DedicatedServerBootstrap.CreateFor(this);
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
