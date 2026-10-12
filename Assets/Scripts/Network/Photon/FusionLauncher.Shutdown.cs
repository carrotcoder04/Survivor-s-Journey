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
                _isDedicatedServerSession = false;
                _serverSessionId = string.Empty;
                _serverTicketSigningKeys = Array.Empty<DedicatedServerTicketSigningKey>();
                _serverJoinTicketLifetimeSeconds = 300;
                _consumedAdmissionNonces.Clear();
                _connectedUserIds.Clear();
                _gameplaySceneLoaded = false;
                _matchSceneTransitionStarted = false;
                _gameplaySpawner = null;
                UnregisterLobbyManager();
                _lobbyCoordinator.Clear();
                _inputCollector.Reset();
                _suppressShutdownEvent = false;
                ReturnToMainMenu();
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
            bool serverDisconnected = _serverDisconnected;
            bool suppressEvent = _suppressShutdownEvent;

            _activeRunner.RemoveCallbacks(this);
            _callbacksRegistered = false;
            _activeRunner = null;
            _isStarting = false;
            _isClientSession = false;
            _isDedicatedServerSession = false;
            _serverSessionId = string.Empty;
            _serverTicketSigningKeys = Array.Empty<DedicatedServerTicketSigningKey>();
            _serverJoinTicketLifetimeSeconds = 300;
            _consumedAdmissionNonces.Clear();
            _connectedUserIds.Clear();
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

            if (!suppressEvent)
            {
                if (wasStarting)
                    PublishFailure(message);
                else
                    SessionClosed?.Invoke(message);
            }

            _suppressShutdownEvent = false;
            if (shutdownReason != ShutdownReason.Ok || serverDisconnected || suppressEvent)
                ReturnToMainMenu();
        }

        private void PublishStatus(string message)
        {
            Debug.Log($"[Session] {message}");
        }

        private void PublishFailure(string message)
        {
            _isStarting = false;
            LastError = string.IsNullOrWhiteSpace(message)
                ? "The network session failed."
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
            string normalized = string.IsNullOrWhiteSpace(playerName) ? "Player" : playerName.Trim();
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
                return "The dedicated server left the room.";

            switch (reason)
            {
                case ShutdownReason.GameNotFound:
                    return "Room was not found.";
                case ShutdownReason.GameIsFull:
                    return "Room is full.";
                case ShutdownReason.GameClosed:
                case ShutdownReason.DisconnectedByPluginLogic:
                    return "Room is closed or the match has already started.";
                case ShutdownReason.ConnectionTimeout:
                case ShutdownReason.PhotonCloudTimeout:
                case ShutdownReason.OperationTimeout:
                    return "Connection to the server timed out.";
                case ShutdownReason.Ok:
                    return "Left the room.";
                default:
                    return "Could not connect to the room.";
            }
        }

        private void ReturnToMainMenu()
        {
            if (SceneManager.GetActiveScene().name == mainMenuSceneName)
                return;

            SceneManager.LoadScene(mainMenuSceneName);
        }
    }
}
