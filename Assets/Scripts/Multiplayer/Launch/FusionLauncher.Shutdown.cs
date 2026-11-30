using System;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Network.Photon
{
    /// <summary>
    /// Owns cancellation, rollback, and user-visible session shutdown outcomes.
    /// </summary>
    public sealed partial class FusionLauncher
    {
        private async Task ShutdownAsync()
        {
            _sessionCancellation?.Cancel();

            if (_activeRunner == null || !_activeRunner.IsRunning)
            {
                if (_activeRunner != null && _callbacksRegistered)
                    _activeRunner.RemoveCallbacks(this);

                _callbacksRegistered = false;
                _activeRunner = null;
                _isStarting = false;
                _serverSessionId = string.Empty;
                _serverTicketSecret = string.Empty;
                _serverJoinTicketLifetimeSeconds = 300;
                _consumedAdmissionNonces.Clear();
                _admittedUsers.Clear();
                _pendingAdmissions.Clear();
                _gameplaySceneLoaded = false;
                _matchSceneTransitionStarted = false;
                _gameplaySpawner = null;
                UnregisterLobbyManager();
                _lobbyCoordinator.Clear();
                _inputCollector.Reset();
                _suppressShutdownEvent = false;
                _isDedicatedServerSession = false;
                // Clients and the dedicated server both reload Home: the dedicated server waits there, idle,
                // for the next room the backend assigns.
                string fallback = _serverDisconnected ? "Máy chủ trận đã rời phòng." : "Đã rời phòng.";
                ReturnToMainMenu(ResolveClientEndMessage(string.IsNullOrWhiteSpace(LastError) ? fallback : LastError, true));
                return;
            }

            await _activeRunner.Shutdown();
        }

        private void AbortSession(string message)
        {
            if (_suppressShutdownEvent)
                return;

            PublishFailure(message);
            _suppressShutdownEvent = true;
            _ = ShutdownAsync();
        }

        private void HandleRunnerShutdown(NetworkRunner shutdownRunner, ShutdownReason shutdownReason)
        {
            if (_activeRunner != shutdownRunner)
                return;

            bool wasStarting = _isStarting;
            bool wasClientSession = _isClientSession;
            // A timeout or a lost connection in a running match (not leaving on purpose): try to rejoin from Home.
            if (shutdownReason != ShutdownReason.Ok && IsClientInRunningMatch())
                PendingRejoin = true;
            bool serverDisconnected = _serverDisconnected;
            bool suppressEvent = _suppressShutdownEvent;

            _activeRunner.RemoveCallbacks(this);
            _callbacksRegistered = false;
            _activeRunner = null;
            _isStarting = false;
            _isClientSession = false;
            _isDedicatedServerSession = false;
            _serverSessionId = string.Empty;
            _serverTicketSecret = string.Empty;
            _serverJoinTicketLifetimeSeconds = 300;
            _consumedAdmissionNonces.Clear();
            _admittedUsers.Clear();
            _pendingAdmissions.Clear();
            _serverDisconnected = false;
            _gameplaySceneLoaded = false;
            _matchSceneTransitionStarted = false;
            _gameplaySpawner = null;
            UnregisterLobbyManager();
            _lobbyCoordinator.Clear();
            _inputCollector.Reset();

            string message = string.IsNullOrWhiteSpace(LastError)
                ? GetShutdownMessage(shutdownReason, wasClientSession, serverDisconnected)
                : LastError;
            message = ResolveClientEndMessage(message, wasClientSession);

            if (!suppressEvent)
            {
                if (wasStarting)
                    PublishFailure(message);
                else
                    SessionClosed?.Invoke(message);
            }

            _suppressShutdownEvent = false;

            // Everyone goes back to a freshly loaded Home scene: the runner (and this FusionNetworkRoot)
            // cannot be reused after shutdown, whether the player left on purpose (ShutdownReason.Ok),
            // was kicked, or the server ended the match. The dedicated server has already reported the
            // closed room through DedicatedServerBootstrap and waits in Home for the next one.
            ReturnToMainMenu(message);
        }

        /// <summary>A client that saw the final result returns Home with that result instead of a network message.</summary>
        private static string ResolveClientEndMessage(string message, bool isClient)
        {
            MatchPhase? observedResult = MatchDirector.LastObservedResult;
            if (!isClient || !observedResult.HasValue)
                return message;

            return observedResult.Value == MatchPhase.Victory
                ? "Trận đấu kết thúc: CHIẾN THẮNG."
                : "Trận đấu kết thúc: THẤT BẠI.";
        }

        private void PublishStatus(string message)
        {
            Debug.Log($"[Session] {message}");
        }

        private void PublishFailure(string message)
        {
            _isStarting = false;
            LastError = string.IsNullOrWhiteSpace(message)
                ? "Phiên kết nối mạng bị lỗi."
                : message;

            if (_sessionFailurePublished)
                return;

            _sessionFailurePublished = true;
            SessionFailed?.Invoke(LastError);
            Debug.LogError($"[Session] {LastError}");
        }

        private bool FailStart(string message)
        {
            LastError = message;
            Debug.LogError($"[Session] {message}");
            return false;
        }

        private bool ValidateConfiguredDependencies()
        {
            bool isValid = true;
            if (runner == null)
            {
                Debug.LogError("[Fusion] NetworkRunner is not assigned on FusionLauncher.");
                isValid = false;
            }

            if (sceneManager == null)
            {
                Debug.LogError("[Fusion] NetworkSceneManagerDefault is not assigned on FusionLauncher.");
                isValid = false;
            }

            if (lobbyManagerPrefab == null)
            {
                Debug.LogError("[Fusion] LobbyManager prefab is not assigned on FusionLauncher.");
                isValid = false;
            }

            if (_sceneTransition == null)
                _sceneTransition = new FusionSceneTransition(loadingSceneName, gameplaySceneName);

            return isValid;
        }

        private bool IsCurrentSession(int currentSessionId, NetworkRunner sessionRunner)
        {
            return currentSessionId == _sessionId
                && _activeRunner == sessionRunner
                && sessionRunner != null;
        }

        private static string NormalizeRoomCode(string roomCode)
        {
            return string.IsNullOrWhiteSpace(roomCode) ? string.Empty : roomCode.Trim();
        }

        private static string NormalizePlayerName(string playerName)
        {
            string normalized = string.IsNullOrWhiteSpace(playerName) ? "Người chơi" : playerName.Trim();
            return normalized.Length <= 31 ? normalized : normalized.Substring(0, 31);
        }

        private static bool IsValidRoomCode(string roomCode)
        {
            if (roomCode.Length != 6)
                return false;

            foreach (char character in roomCode)
            {
                if (character < '0' || character > '9')
                    return false;
            }

            return true;
        }

        private static string GetStartFailureMessage(StartGameResult result)
        {
            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
                return result.ErrorMessage;

            return GetShutdownMessage(result.ShutdownReason, false, false);
        }

        private static string GetShutdownMessage(
            ShutdownReason reason,
            bool wasClientSession,
            bool serverDisconnected)
        {
            if (wasClientSession && serverDisconnected)
                return "Máy chủ trận đã rời phòng.";

            switch (reason)
            {
                case ShutdownReason.GameNotFound:
                    return "Không tìm thấy phòng.";
                case ShutdownReason.GameIsFull:
                    return "Phòng đã đầy.";
                case ShutdownReason.GameClosed:
                case ShutdownReason.DisconnectedByPluginLogic:
                    return "Phòng đã đóng hoặc trận đấu đã bắt đầu.";
                case ShutdownReason.ConnectionTimeout:
                case ShutdownReason.PhotonCloudTimeout:
                case ShutdownReason.OperationTimeout:
                    return "Kết nối tới máy chủ bị quá thời gian.";
                case ShutdownReason.Ok:
                    return "Đã rời phòng.";
                default:
                    return "Không kết nối được tới phòng.";
            }
        }

        /// <summary>
        /// Retires this launcher (its runner is spent) and reloads Home, which brings a fresh
        /// FusionNetworkRoot. The reload happens even when Home is already active.
        /// </summary>
        private void ReturnToMainMenu(string message)
        {
            PendingMenuMessage = message;
            if (_active == this)
                _active = null;

            Destroy(gameObject);
            SceneManager.LoadScene(mainMenuSceneName);
        }
    }
}
