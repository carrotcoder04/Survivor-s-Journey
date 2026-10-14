using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Owns local server activation, Fusion startup, and backend lifecycle reporting.
    /// It lives on its own DontDestroyOnLoad object: the NetworkRunner destroys its GameObject on
    /// shutdown, and the final "ended" report plus Application.Quit must survive that.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    [DisallowMultipleComponent]
    public sealed class DedicatedServerBootstrap : MonoBehaviour
    {
        private const int FusionReadyReportAttempts = 3;
        private const float ShutdownQuitTimeoutSeconds = 5f;

        [SerializeField, Min(1)] private int defaultPort = 27015;

        private readonly DedicatedServerBackendClient _backendClient = new DedicatedServerBackendClient();
        private FusionLauncher _fusionLauncher;
        private DedicatedServerLaunchOptions _launchOptions;
        private DedicatedServerSessionMetadata _sessionMetadata;
        private Coroutine _emptyRoomCoroutine;
        private IReadOnlyList<string> _pendingPlayersSnapshot;
        private bool _playersReportInFlight;
        private bool _hasStartedFusion;
        private bool _hasEverAcceptedClient;
        private bool _shutdownRequested;

        public static DedicatedServerBootstrap Active { get; private set; }

        /// <summary>
        /// Creates the bootstrap on a dedicated object so it is not destroyed with the runner.
        /// </summary>
        public static DedicatedServerBootstrap CreateFor(FusionLauncher launcher)
        {
            if (Active != null)
                return Active;

            GameObject host = new GameObject(nameof(DedicatedServerBootstrap));
            DontDestroyOnLoad(host);
            DedicatedServerBootstrap bootstrap = host.AddComponent<DedicatedServerBootstrap>();
            bootstrap.Bind(launcher);
            return bootstrap;
        }

        private void Awake()
        {
            // Older scene setups placed this component on FusionNetworkRoot, which the runner destroys
            // on shutdown. That copy stays inert; FusionLauncher creates the standalone instance.
            if (!DedicatedServerLaunchOptions.IsDedicatedServerProcess
                || (Active != null && Active != this)
                || GetComponent<FusionLauncher>() != null)
            {
                enabled = false;
                return;
            }

            Active = this;
            DedicatedServerPresentationController.EnsureOn(gameObject);
            ushort fallbackPort = (ushort)Mathf.Clamp(defaultPort, 1, ushort.MaxValue);
            _launchOptions = DedicatedServerLaunchOptions.Resolve(fallbackPort, LobbyManager.MaxPlayers);
        }

        private void Bind(FusionLauncher launcher)
        {
            if (!enabled || launcher == null || _fusionLauncher == launcher)
                return;

            _fusionLauncher = launcher;
            _fusionLauncher.SessionStarted += HandleFusionStarted;
            _fusionLauncher.SessionFailed += HandleFusionFailed;
            _fusionLauncher.SessionClosed += HandleFusionClosed;
            _fusionLauncher.AuthoritativeMatchStarted += HandleAuthoritativeMatchStarted;
            _fusionLauncher.AuthoritativeMatchEnded += HandleAuthoritativeMatchEnded;
            _fusionLauncher.ServerPlayerJoined += HandleServerPlayerJoined;
            _fusionLauncher.ServerPlayersChanged += HandleServerPlayersChanged;
            _fusionLauncher.ServerBecameEmpty += HandleServerBecameEmpty;
        }

        private void Start()
        {
            if (!enabled)
                return;

            if (_fusionLauncher == null)
            {
                Debug.LogError("[SERVER] DedicatedServerBootstrap requires FusionLauncher.", this);
                Application.Quit();
                return;
            }

            StartLocalLifecycle();
        }

        private void OnDestroy()
        {
            if (Active == this)
                Active = null;

            if (_emptyRoomCoroutine != null)
                StopCoroutine(_emptyRoomCoroutine);

            if (_fusionLauncher != null)
            {
                _fusionLauncher.SessionStarted -= HandleFusionStarted;
                _fusionLauncher.SessionFailed -= HandleFusionFailed;
                _fusionLauncher.SessionClosed -= HandleFusionClosed;
                _fusionLauncher.AuthoritativeMatchStarted -= HandleAuthoritativeMatchStarted;
                _fusionLauncher.AuthoritativeMatchEnded -= HandleAuthoritativeMatchEnded;
                _fusionLauncher.ServerPlayerJoined -= HandleServerPlayerJoined;
                _fusionLauncher.ServerPlayersChanged -= HandleServerPlayersChanged;
                _fusionLauncher.ServerBecameEmpty -= HandleServerBecameEmpty;
            }
        }

        /// <summary>
        /// Allows authoritative game-end code to close the room without depending on gameplay UI.
        /// </summary>
        public void EndMatch(string reason, MatchEndReport result = null)
        {
            BeginEndedShutdown(string.IsNullOrWhiteSpace(reason) ? "GameFinished" : reason.Trim(), result);
        }

        private void StartLocalLifecycle()
        {
            Debug.Log("[SERVER] Booting local dedicated server.", this);
            if (!_launchOptions.HasBackendMetadata)
            {
                Debug.LogError(
                    "[SERVER] Local dedicated server requires backend allocation arguments and secrets. Start it through the backend.",
                    this);
                Application.Quit();
                return;
            }

            StartAllocatedSession(_launchOptions.ToLocalSessionMetadata(), _launchOptions.Port);
        }

        private void StartAllocatedSession(DedicatedServerSessionMetadata metadata, ushort port)
        {
            if (_hasStartedFusion || _shutdownRequested)
                return;

            string error = "Session metadata is missing.";
            if (metadata == null || !metadata.IsValid(out error))
            {
                Debug.LogError($"[SERVER] Dedicated server metadata is invalid: {error}", this);
                Application.Quit();
                return;
            }

            _sessionMetadata = metadata;
            _hasStartedFusion = true;
            Debug.Log($"[SERVER] Booting ServerId={metadata.serverId} RoomId={metadata.roomCode}.");
            StartCoroutine(_backendClient.ReportFusionStarting(metadata));
            if (!_fusionLauncher.StartDedicatedServer(
                    metadata.roomCode,
                    port,
                    metadata.photonRegion,
                    metadata.joinTicketSigningKeys,
                    metadata.serverSessionId,
                    metadata.joinTicketLifetimeSeconds,
                    metadata.maxPlayers))
            {
                StartCoroutine(ReportFailureThenQuit("FusionStartRejected", _fusionLauncher.LastError));
                return;
            }

            Debug.Log($"[FUSION] Starting GameMode.Server for room {metadata.roomCode} in {metadata.photonRegion}.");
        }

        private void HandleFusionStarted(string roomCode)
        {
            if (_sessionMetadata == null || !string.Equals(roomCode, _sessionMetadata.roomCode, StringComparison.Ordinal))
                return;

            Debug.Log($"[FUSION] Session {roomCode} started. Reporting FusionReady.");
            _hasEverAcceptedClient = _fusionLauncher != null
                && _fusionLauncher.LobbyManager != null
                && _fusionLauncher.LobbyManager.CountPlayers() > 0;
            StartCoroutine(ConfirmFusionReadyAndStartRoomTimer());
        }

        private void HandleFusionFailed(string message)
        {
            if (_sessionMetadata == null || _shutdownRequested)
                return;

            StartCoroutine(ReportFailureThenQuit("FusionStartFailed", message));
        }

        private void HandleFusionClosed(string message)
        {
            if (_sessionMetadata == null || _shutdownRequested)
                return;

            StartCoroutine(ReportFailureThenQuit("FusionSessionClosed", message));
        }

        private void HandleAuthoritativeMatchStarted()
        {
            if (_sessionMetadata == null || _shutdownRequested)
                return;

            StartCoroutine(_backendClient.ReportMatchStarted(_sessionMetadata));
        }

        private void HandleAuthoritativeMatchEnded(string reason, MatchEndReport report)
        {
            EndMatch(reason, report);
        }

        private void HandleServerPlayerJoined(PlayerRef _)
        {
            _hasEverAcceptedClient = true;
            if (_emptyRoomCoroutine != null)
            {
                StopCoroutine(_emptyRoomCoroutine);
                _emptyRoomCoroutine = null;
            }
        }

        /// <summary>
        /// Sends the latest admitted-user snapshot. Only one request is in flight; newer snapshots
        /// replace older pending ones so the backend never applies an out-of-order list.
        /// </summary>
        private void HandleServerPlayersChanged(IReadOnlyList<string> userIds)
        {
            if (_sessionMetadata == null || _shutdownRequested)
                return;

            _pendingPlayersSnapshot = userIds;
            if (!_playersReportInFlight)
                StartCoroutine(SendPlayerSnapshots());
        }

        private IEnumerator SendPlayerSnapshots()
        {
            _playersReportInFlight = true;
            while (_pendingPlayersSnapshot != null && !_shutdownRequested)
            {
                IReadOnlyList<string> snapshot = _pendingPlayersSnapshot;
                _pendingPlayersSnapshot = null;
                yield return _backendClient.ReportPlayers(_sessionMetadata, snapshot, null);
            }

            _playersReportInFlight = false;
        }

        private void HandleServerBecameEmpty()
        {
            if (_hasEverAcceptedClient)
                BeginEndedShutdown("AllPlayersLeft", null);
        }

        private void StartEmptyRoomTimer()
        {
            if (_emptyRoomCoroutine != null || _sessionMetadata.emptyRoomTimeoutSeconds <= 0)
                return;

            _emptyRoomCoroutine = StartCoroutine(ShutdownIfRoomRemainsEmpty());
        }

        private IEnumerator ConfirmFusionReadyAndStartRoomTimer()
        {
            bool acknowledged = false;
            yield return _backendClient.ReportFusionReadyWithRetry(
                _sessionMetadata,
                FusionReadyReportAttempts,
                success => acknowledged = success);

            if (_shutdownRequested)
                yield break;

            if (!acknowledged)
            {
                yield return ReportFailureThenQuit(
                    "FusionReadyCallbackFailed",
                    "Backend did not acknowledge FusionReady after retries.");
                yield break;
            }

            StartEmptyRoomTimer();
        }

        private IEnumerator ShutdownIfRoomRemainsEmpty()
        {
            yield return new WaitForSecondsRealtime(_sessionMetadata.emptyRoomTimeoutSeconds);
            _emptyRoomCoroutine = null;
            if (!_hasEverAcceptedClient)
                BeginEndedShutdown("EmptyRoomTimeout", null);
        }

        private void BeginEndedShutdown(string reason, MatchEndReport result)
        {
            if (_shutdownRequested)
                return;

            _shutdownRequested = true;
            if (_sessionMetadata == null)
            {
                Application.Quit();
                return;
            }

            StartCoroutine(ReportEndedThenQuit(reason, result));
        }

        private IEnumerator ReportEndedThenQuit(string reason, MatchEndReport result)
        {
            Debug.Log($"[SERVER] Ending room {_sessionMetadata.roomCode}: {reason}.");
            yield return _backendClient.ReportEnded(_sessionMetadata, reason, result);
            yield return ShutdownFusionThenQuit();
        }

        private IEnumerator ReportFailureThenQuit(string reason, string message)
        {
            if (_shutdownRequested)
                yield break;

            _shutdownRequested = true;
            Debug.LogError($"[SERVER] Room failed: {reason} {message}");
            yield return _backendClient.ReportFailed(_sessionMetadata, reason, message ?? string.Empty);
            yield return ShutdownFusionThenQuit();
        }

        private IEnumerator ShutdownFusionThenQuit()
        {
            if (_fusionLauncher != null)
                _fusionLauncher.Shutdown();

            float deadline = Time.realtimeSinceStartup + ShutdownQuitTimeoutSeconds;
            while (_fusionLauncher != null && _fusionLauncher.IsRunning && Time.realtimeSinceStartup < deadline)
                yield return null;

            Application.Quit();
        }
    }
}
