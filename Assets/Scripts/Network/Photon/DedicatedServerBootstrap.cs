using System;
using System.Collections;
using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Owns local server activation, Fusion startup, and backend lifecycle reporting.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    [DisallowMultipleComponent]
    public sealed class DedicatedServerBootstrap : MonoBehaviour
    {
        private const int FusionReadyReportAttempts = 3;

        [SerializeField] private FusionLauncher fusionLauncher;
        [SerializeField] private string defaultSessionName = "541940";
        [SerializeField, Min(1)] private int defaultPort = 27015;

        private readonly DedicatedServerBackendClient _backendClient = new DedicatedServerBackendClient();
        private DedicatedServerLaunchOptions _launchOptions;
        private DedicatedServerSessionMetadata _sessionMetadata;
        private Coroutine _emptyRoomCoroutine;
        private bool _hasStartedFusion;
        private bool _hasEverAcceptedClient;
        private bool _shutdownRequested;

        private void Awake()
        {
            if (!DedicatedServerLaunchOptions.IsDedicatedServerProcess)
            {
                enabled = false;
                return;
            }

            DedicatedServerPresentationController.EnsureOn(gameObject);
            fusionLauncher ??= GetComponent<FusionLauncher>();
            ushort fallbackPort = (ushort)Mathf.Clamp(defaultPort, 1, ushort.MaxValue);
            _launchOptions = DedicatedServerLaunchOptions.Resolve(defaultSessionName, fallbackPort);
            if (fusionLauncher != null)
            {
                fusionLauncher.SessionStarted += HandleFusionStarted;
                fusionLauncher.SessionFailed += HandleFusionFailed;
                fusionLauncher.SessionClosed += HandleFusionClosed;
                fusionLauncher.AuthoritativeMatchStarted += HandleAuthoritativeMatchStarted;
                fusionLauncher.ServerPlayerJoined += HandleServerPlayerJoined;
                fusionLauncher.ServerBecameEmpty += HandleServerBecameEmpty;
            }
        }

        private void Start()
        {
            if (!enabled)
                return;

            if (fusionLauncher == null)
            {
                Debug.LogError("[SERVER] DedicatedServerBootstrap requires FusionLauncher.", this);
                Application.Quit();
                return;
            }

            StartLocalLifecycle();
        }

        private void OnDestroy()
        {
            if (_emptyRoomCoroutine != null)
                StopCoroutine(_emptyRoomCoroutine);

            if (fusionLauncher != null)
            {
                fusionLauncher.SessionStarted -= HandleFusionStarted;
                fusionLauncher.SessionFailed -= HandleFusionFailed;
                fusionLauncher.SessionClosed -= HandleFusionClosed;
                fusionLauncher.AuthoritativeMatchStarted -= HandleAuthoritativeMatchStarted;
                fusionLauncher.ServerPlayerJoined -= HandleServerPlayerJoined;
                fusionLauncher.ServerBecameEmpty -= HandleServerBecameEmpty;
            }

        }

        /// <summary>
        /// Allows authoritative game-end code to close the room without depending on gameplay UI.
        /// </summary>
        public void EndMatch(string reason)
        {
            BeginEndedShutdown(string.IsNullOrWhiteSpace(reason) ? "GameFinished" : reason.Trim());
        }

        private void StartLocalLifecycle()
        {
            Debug.Log("[SERVER] Booting local dedicated server.", this);
            if (!_launchOptions.HasBackendMetadata)
            {
                Debug.LogError(
                    "[SERVER] Local dedicated server requires backend allocation arguments. Start it through the backend Local mode.",
                    this);
                Application.Quit();
                return;
            }

            DedicatedServerSessionMetadata metadata = _launchOptions.ToLocalSessionMetadata();
            StartAllocatedSession(metadata, _launchOptions.Port);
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

            if (!DedicatedServerTicketValidator.IsValid(metadata, out error))
            {
                Debug.LogError($"[SERVER] Dedicated server ticket is invalid: {error}", this);
                Application.Quit();
                return;
            }

            Debug.Log("[SERVER] Server ticket valid.", this);
            _sessionMetadata = metadata;
            _hasStartedFusion = true;
            Debug.Log($"[SERVER] Booting ServerId={metadata.serverId} RoomId={metadata.roomCode}.");
            StartCoroutine(_backendClient.ReportFusionStarting(metadata));
            if (!fusionLauncher.StartDedicatedServer(
                    metadata.roomCode,
                    port,
                    metadata.photonRegion,
                    metadata.joinTicketSigningKeys,
                    metadata.serverSessionId,
                    metadata.joinTicketLifetimeSeconds))
            {
                StartCoroutine(ReportMetadataFailureThenQuit(
                    metadata,
                    "FusionStartRejected",
                    fusionLauncher.LastError));
                return;
            }

            Debug.Log($"[FUSION] Starting GameMode.Server for room {metadata.roomCode} in {metadata.photonRegion}.");
        }

        private void HandleFusionStarted(string roomCode)
        {
            if (_sessionMetadata == null || !string.Equals(roomCode, _sessionMetadata.roomCode, StringComparison.Ordinal))
                return;

            Debug.Log($"[FUSION] Session {roomCode} started. Reporting FusionReady.");
            _hasEverAcceptedClient = fusionLauncher != null
                && fusionLauncher.LobbyManager != null
                && fusionLauncher.LobbyManager.CountPlayers() > 0;
            StartCoroutine(ConfirmFusionReadyAndStartRoomTimer());
        }

        private void HandleFusionFailed(string message)
        {
            if (_sessionMetadata == null || _shutdownRequested)
                return;

            StartCoroutine(ReportMetadataFailureThenQuit(_sessionMetadata, "FusionStartFailed", message));
        }

        private void HandleFusionClosed(string message)
        {
            if (_sessionMetadata == null || _shutdownRequested)
                return;

            StartCoroutine(ReportMetadataFailureThenQuit(_sessionMetadata, "FusionSessionClosed", message));
        }

        private void HandleAuthoritativeMatchStarted()
        {
            if (_sessionMetadata == null || _shutdownRequested)
                return;

            StartCoroutine(_backendClient.ReportMatchStarted(_sessionMetadata));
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

        private void HandleServerBecameEmpty()
        {
            if (_hasEverAcceptedClient)
                BeginEndedShutdown("AllPlayersLeft");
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
                yield return ReportMetadataFailureThenQuit(
                    _sessionMetadata,
                    "FusionReadyCallbackFailed",
                    "Backend did not acknowledge FusionReady after retries.");
                yield break;
            }

            StartEmptyRoomTimer();
        }

        private IEnumerator ShutdownIfRoomRemainsEmpty()
        {
            yield return new WaitForSeconds(_sessionMetadata.emptyRoomTimeoutSeconds);
            _emptyRoomCoroutine = null;
            if (!_hasEverAcceptedClient)
                BeginEndedShutdown("EmptyRoomTimeout");
        }

        private void BeginEndedShutdown(string reason)
        {
            if (_shutdownRequested)
                return;

            _shutdownRequested = true;
            if (_sessionMetadata == null)
            {
                Application.Quit();
                return;
            }

            StartCoroutine(ReportEndedThenQuit(_sessionMetadata, reason));
        }

        private IEnumerator ReportEndedThenQuit(DedicatedServerSessionMetadata metadata, string reason)
        {
            yield return _backendClient.ReportEnded(metadata, reason);
            fusionLauncher?.Shutdown();
            yield return null;
            Application.Quit();
        }

        private IEnumerator ReportMetadataFailureThenQuit(
            DedicatedServerSessionMetadata metadata,
            string reason,
            string message)
        {
            if (_shutdownRequested)
                yield break;

            _shutdownRequested = true;
            yield return _backendClient.ReportFailed(metadata, reason, message ?? string.Empty);
            fusionLauncher?.Shutdown();
            yield return null;
            Application.Quit();
        }
    }
}
