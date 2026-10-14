using System;
using System.Threading;
using System.Threading.Tasks;
using Network.Photon;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// Coordinates Home UI with backend room orchestration before starting a Fusion client session.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeController : MonoBehaviour
    {
        public const string RoomPlayerPrefsKey = "Survivor.RoomName";

        [SerializeField] private InputField roomCodeInput;
        [SerializeField] private Text statusText;
        [SerializeField] private Button createButton;
        [SerializeField] private Button joinButton;
        [SerializeField] private RoomPanelController roomPanel;
        [SerializeField] private ClientLauncher clientLauncher;
        [SerializeField] private RoomApiClient roomApiClient;
        [SerializeField] private string localPlayerName = "Player";
        [Tooltip("Leave empty to use the backend's GameServer:DefaultPhotonRegion (single source of truth).")]
        [SerializeField] private string preferredPhotonRegion = string.Empty;
        [SerializeField, Min(1)] private int roomReadyTimeoutSeconds = 120;

        private bool _isConnecting;
        private bool _isInitialized;
        private CancellationTokenSource _roomRequestCancellation;

        private void Start()
        {
            if (DedicatedServerLaunchOptions.IsDedicatedServerProcess)
            {
                enabled = false;
                return;
            }

            if (clientLauncher == null && FusionLauncher.Active != null)
                clientLauncher = FusionLauncher.Active.GetComponent<ClientLauncher>();
            if (roomApiClient == null && FusionLauncher.Active != null)
                roomApiClient = FusionLauncher.Active.GetComponent<RoomApiClient>();

            if (!ValidateUiReferences())
                return;

            createButton.onClick.AddListener(CreateRoom);
            joinButton.onClick.AddListener(JoinRoomFromInput);
            roomPanel.StartRequested += StartRoom;
            roomPanel.LeaveRequested += LeaveRoom;
            clientLauncher.SessionStarted += HandleSessionStarted;
            clientLauncher.SessionFailed += HandleSessionFailed;
            clientLauncher.SessionClosed += HandleSessionClosed;
            clientLauncher.LobbyManagerAvailable += HandleLobbyManagerAvailable;

            roomPanel.Hide();
            _isInitialized = true;

            // Set by FusionLauncher when a session ended and Home was reloaded with a fresh network root.
            if (!string.IsNullOrWhiteSpace(FusionLauncher.PendingMenuMessage))
            {
                SetStatus(FusionLauncher.PendingMenuMessage);
                FusionLauncher.PendingMenuMessage = null;
            }
        }

        private void OnDestroy()
        {
            CancelRoomRequest();
            if (!_isInitialized)
                return;

            if (createButton != null)
                createButton.onClick.RemoveListener(CreateRoom);
            if (joinButton != null)
                joinButton.onClick.RemoveListener(JoinRoomFromInput);

            if (roomPanel != null)
            {
                roomPanel.StartRequested -= StartRoom;
                roomPanel.LeaveRequested -= LeaveRoom;
            }

            if (clientLauncher != null)
            {
                clientLauncher.SessionStarted -= HandleSessionStarted;
                clientLauncher.SessionFailed -= HandleSessionFailed;
                clientLauncher.SessionClosed -= HandleSessionClosed;
                clientLauncher.LobbyManagerAvailable -= HandleLobbyManagerAvailable;
            }
        }

        /// <summary>Room code currently shown in the input (filled after Create succeeds).</summary>
        public string CurrentRoomCode => roomCodeInput != null ? roomCodeInput.text : string.Empty;
        public string CurrentStatus => statusText != null ? statusText.text : string.Empty;

        /// <summary>Same as pressing Create (used by the local smoke-test driver).</summary>
        public void RequestCreateRoom()
        {
            CreateRoom();
        }

        /// <summary>Same as typing a code and pressing Join (used by the local smoke-test driver).</summary>
        public void RequestJoinRoom(string roomCode)
        {
            if (roomCodeInput != null)
                roomCodeInput.text = roomCode ?? string.Empty;
            JoinRoomFromInput();
        }

        private bool ValidateUiReferences()
        {
            if (roomCodeInput != null
                && statusText != null
                && createButton != null
                && joinButton != null
                && roomPanel != null
                && clientLauncher != null
                && roomApiClient != null)
            {
                return true;
            }

            Debug.LogError("[HomeController] Home UI, backend, or Fusion service references are missing.");
            return false;
        }

        private void CreateRoom()
        {
            if (!_isConnecting)
                _ = CreateRoomAsync();
        }

        private void JoinRoomFromInput()
        {
            if (!_isConnecting)
                _ = JoinRoomAsync(roomCodeInput != null ? roomCodeInput.text : string.Empty);
        }

        private Task CreateRoomAsync()
        {
            return RunRoomRequestAsync("Đang cấp máy chủ...", async (sessionTicket, cancellationToken) =>
            {
                RoomApiResult result = await roomApiClient.CreateRoomAsync(
                    preferredPhotonRegion,
                    sessionTicket,
                    cancellationToken);
                if (!result.IsSuccess || result.Room == null || !IsValidRoomCode(result.Room.roomCode))
                {
                    ResetToMenu(GetApiError(result, "Không thể cấp máy chủ."));
                    return;
                }

                roomCodeInput.text = result.Room.roomCode;
                await WaitForReadyAndJoinAsync(result.Room.roomCode, sessionTicket, cancellationToken);
            });
        }

        private Task JoinRoomAsync(string roomCode)
        {
            roomCode = NormalizeRoomCode(roomCode);
            if (!IsValidRoomCode(roomCode))
            {
                SetStatus("Mã phòng phải gồm đúng 6 chữ số.");
                return Task.CompletedTask;
            }

            return RunRoomRequestAsync(
                "Đang kiểm tra phòng...",
                (sessionTicket, cancellationToken) =>
                    WaitForReadyAndJoinAsync(roomCode, sessionTicket, cancellationToken));
        }

        /// <summary>
        /// Shared create/join pipeline: lock UI, authenticate, run the request body,
        /// and map cancellation/exceptions to a menu reset.
        /// </summary>
        private async Task RunRoomRequestAsync(
            string busyStatus,
            Func<string, CancellationToken, Task> request)
        {
            CancellationToken cancellationToken = BeginRoomRequest();
            _isConnecting = true;
            SetEntryInteractable(false);
            SetStatus(busyStatus);

            try
            {
                PlayerSessionTicketResult authentication = await roomApiClient
                    .EnsurePlayerAuthenticationAsync(cancellationToken);
                if (!authentication.IsSuccess)
                {
                    ResetToMenu(authentication.ErrorMessage);
                    return;
                }

                await request(authentication.SessionTicket, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // Leave or object destruction deliberately cancels the in-flight request.
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                ResetToMenu("Không thể kết nối máy chủ.");
            }
        }

        private async Task WaitForReadyAndJoinAsync(
            string roomCode,
            string sessionTicket,
            CancellationToken cancellationToken)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(roomReadyTimeoutSeconds);
            while (!cancellationToken.IsCancellationRequested)
            {
                RoomApiResult result = await roomApiClient.GetRoomAsync(
                    roomCode,
                    sessionTicket,
                    cancellationToken);
                if (!result.IsSuccess || result.Room == null)
                {
                    ResetToMenu(GetApiError(result, "Không tìm thấy phòng."));
                    return;
                }

                RoomApiRoom room = result.Room;
                if (room.IsReady)
                {
                    if (string.IsNullOrWhiteSpace(room.photonRegion))
                    {
                        ResetToMenu("Máy chủ phòng chưa sẵn sàng.");
                        return;
                    }

                    RoomApiResult joinResult = await roomApiClient.JoinRoomAsync(
                        roomCode,
                        GetLocalPlayerName(),
                        sessionTicket,
                        cancellationToken);
                    if (!joinResult.IsSuccess
                        || joinResult.Room == null
                        || string.IsNullOrWhiteSpace(joinResult.Room.photonRegion)
                        || string.IsNullOrWhiteSpace(joinResult.Room.joinTicket))
                    {
                        ResetToMenu(GetApiError(joinResult, "Unable to join room."));
                        return;
                    }

                    BeginJoinSession(roomCode, joinResult.Room.photonRegion, joinResult.Room.joinTicket);
                    return;
                }

                string terminalMessage = GetTerminalRoomMessage(room.status);
                if (terminalMessage != null)
                {
                    ResetToMenu(terminalMessage);
                    return;
                }

                if (DateTime.UtcNow >= deadline)
                {
                    ResetToMenu("Máy chủ phòng không sẵn sàng kịp thời. Vui lòng thử lại.");
                    return;
                }

                SetStatus("Phòng đang được khởi tạo...");
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            }
        }

        private void BeginJoinSession(string roomCode, string photonRegion, string joinTicket)
        {
            if (clientLauncher == null || clientLauncher.IsRunning)
            {
                ResetToMenu("Không thể tham gia phòng.");
                return;
            }

            roomPanel.Prepare(roomCode);
            SetLobbyStatus($"Joining room {roomCode}...");
            bool started = clientLauncher.JoinDedicatedRoom(
                roomCode,
                photonRegion,
                joinTicket);
            if (!started)
                HandleSessionFailed(clientLauncher.LastError);
        }

        private void StartRoom()
        {
            if (!_isConnecting || clientLauncher == null)
                return;

            if (!clientLauncher.RequestMatchStart())
                SetLobbyStatus(clientLauncher.LastError);
        }

        private void LeaveRoom()
        {
            CancelRoomRequest();
            if (!_isConnecting && (clientLauncher == null || !clientLauncher.IsRunning))
                return;

            clientLauncher?.Shutdown();
            ResetToMenu("Đã rời phòng.");
        }

        private void HandleSessionStarted(string roomCode)
        {
            _isConnecting = true;
            SetLobbyStatus($"Room: {roomCode} - waiting for the Room Leader to start...");
        }

        private void HandleSessionFailed(string message)
        {
            ResetToMenu(string.IsNullOrWhiteSpace(message) ? "Không thể kết nối tới phòng." : message);
        }

        private void HandleSessionClosed(string message)
        {
            ResetToMenu(string.IsNullOrWhiteSpace(message) ? "Phiên mạng đã kết thúc." : message);
        }

        private void ResetToMenu(string message)
        {
            CancelRoomRequest();
            _isConnecting = false;
            if (roomPanel != null)
                roomPanel.Hide();
            SetEntryInteractable(true);
            SetStatus(message);
        }

        private void SetLobbyStatus(string message)
        {
            roomPanel?.SetWaitingStatus(message);
        }

        private void HandleLobbyManagerAvailable(LobbyManager lobbyManager)
        {
            roomPanel?.Bind(lobbyManager);
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message ?? string.Empty;
        }

        private void SetEntryInteractable(bool interactable)
        {
            if (createButton != null)
                createButton.interactable = interactable;
            if (joinButton != null)
                joinButton.interactable = interactable;
            if (roomCodeInput != null)
                roomCodeInput.interactable = interactable;
        }

        private CancellationToken BeginRoomRequest()
        {
            CancelRoomRequest();
            _roomRequestCancellation = new CancellationTokenSource();
            return _roomRequestCancellation.Token;
        }

        private void CancelRoomRequest()
        {
            if (_roomRequestCancellation == null)
                return;

            _roomRequestCancellation.Cancel();
            _roomRequestCancellation.Dispose();
            _roomRequestCancellation = null;
        }

        private string GetLocalPlayerName()
        {
            return string.IsNullOrWhiteSpace(localPlayerName) ? "Player" : localPlayerName.Trim();
        }

        private static string GetTerminalRoomMessage(string status)
        {
            if (string.Equals(status, "Failed", StringComparison.OrdinalIgnoreCase))
                return "Không thể khởi tạo phòng.";
            if (string.Equals(status, "InGame", StringComparison.OrdinalIgnoreCase))
                return "Trận đấu đã bắt đầu.";
            if (string.Equals(status, "Ended", StringComparison.OrdinalIgnoreCase))
                return "Phòng đã kết thúc.";

            return null;
        }

        private static string GetApiError(RoomApiResult result, string fallback)
        {
            if (result != null && result.StatusCode == 0)
                return "Không thể kết nối Room API. Hãy chạy backend Dedicated Server rồi thử lại.";

            return result != null && !string.IsNullOrWhiteSpace(result.ErrorMessage)
                ? result.ErrorMessage
                : fallback;
        }

        private static string NormalizeRoomCode(string roomCode)
        {
            return string.IsNullOrWhiteSpace(roomCode) ? string.Empty : roomCode.Trim();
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
    }
}
