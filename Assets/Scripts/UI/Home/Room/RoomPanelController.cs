using System;
using Data.Models;
using Network.Photon;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay
{
    /// <summary>
    /// The single lobby view. It owns lobby buttons, player slots, and lobby state rendering.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomPanelController : MonoBehaviour
    {
        [Header("Entry View")]
        [SerializeField] private GameObject[] entryObjects;

        [Header("Lobby View")]
        [SerializeField] private GameObject lobbyRoot;
        [SerializeField] private Text roomCodeText;
        [SerializeField] private Text waitingStatusText;
        [SerializeField] private Button startButton;
        [SerializeField] private Button readyButton;
        [SerializeField] private Text readyButtonLabel;
        [SerializeField] private Button leaveButton;
        [SerializeField] private RoomPlayerSlotView[] playerSlots;

        private LobbyManager _lobbyManager;

        /// <summary>The waiting-room panel (extra buttons are added here at runtime).</summary>
        public RectTransform LobbyRoot => lobbyRoot != null ? (RectTransform)lobbyRoot.transform : null;

        public event Action StartRequested;
        public event Action LeaveRequested;

        private void Awake()
        {
            startButton?.onClick.AddListener(HandleStartClicked);
            readyButton?.onClick.AddListener(HandleReadyClicked);
            leaveButton?.onClick.AddListener(HandleLeaveClicked);
            HideLobbyControls();
        }

        private void OnDestroy()
        {
            startButton?.onClick.RemoveListener(HandleStartClicked);
            readyButton?.onClick.RemoveListener(HandleReadyClicked);
            leaveButton?.onClick.RemoveListener(HandleLeaveClicked);
            UnbindLobbyManager();
        }

        public void Prepare(string roomCode)
        {
            SetEntryVisible(false);
            lobbyRoot?.SetActive(true);
            SetText(roomCodeText, Loc.Get("room.code", roomCode ?? string.Empty));
            SetStatus(Loc.Get("room.entering"));
            ResetSlots();
            HideLobbyControls();
        }

        public void Hide()
        {
            UnbindLobbyManager();
            lobbyRoot?.SetActive(false);
            SetEntryVisible(true);
        }

        public void Bind(LobbyManager lobbyManager)
        {
            if (_lobbyManager == lobbyManager)
            {
                Refresh();
                return;
            }

            UnbindLobbyManager();
            _lobbyManager = lobbyManager;
            if (_lobbyManager == null)
            {
                HideLobbyControls();
                ResetSlots();
                return;
            }

            _lobbyManager.StateChanged += HandleLobbyStateChanged;
            _lobbyManager.StartRejected += HandleStartRejected;
            Refresh();
        }

        public void SetWaitingStatus(string message)
        {
            SetStatus(message);
        }

        public void SetStatus(string message)
        {
            SetText(waitingStatusText, message);
        }

        private void HandleLobbyStateChanged(LobbyManager _)
        {
            Refresh();
        }

        private void HandleStartRejected(LobbyStartBlocker blocker)
        {
            SetStatus(LobbyManager.DescribeStartBlocker(blocker));
        }

        private void Refresh()
        {
            if (_lobbyManager == null)
            {
                HideLobbyControls();
                ResetSlots();
                return;
            }

            int slotCount = playerSlots != null ? playerSlots.Length : 0;
            for (int index = 0; index < slotCount; index++)
            {
                RoomPlayerSlotView slot = playerSlots[index];
                if (slot == null)
                    continue;

                if (_lobbyManager.TryGetPlayer(index, out LobbyPlayerData player))
                {
                    string leaderPrefix = player.PlayerRef == _lobbyManager.RoomLeader ? "★ " : string.Empty;
                    string state = Loc.Get(player.IsReady ? "room.ready" : "room.not_ready");
                    string className = CharacterClassText.Get((CharacterClass)player.CharacterClass);
                    slot.ShowPlayer(leaderPrefix + player.NickName.ToString(), $"{className}\n{state}", false, player.CharacterClass);
                }
                else
                {
                    slot.ShowEmpty();
                }
            }

            bool isRoomLeader = _lobbyManager.IsLocalRoomLeader();
            bool matchStarted = _lobbyManager.GameStarted;
            int requiredPlayers = _lobbyManager.RequiredPlayersToStart;
            bool canStart = isRoomLeader
                && !matchStarted
                && _lobbyManager.AreAllPlayersReady();
            bool canReady = !matchStarted && !isRoomLeader;

            SetControlState(startButton, isRoomLeader && !matchStarted, canStart);
            SetControlState(readyButton, canReady, canReady);
            SetText(readyButtonLabel, Loc.Get(_lobbyManager.IsLocalPlayerReady() ? "room.cancel_ready" : "room.ready"));

            if (matchStarted)
            {
                SetStatus(Loc.Get("room.starting"));
            }
            else if (_lobbyManager.CountPlayers() < requiredPlayers)
            {
                SetStatus(Loc.Get("room.waiting_players"));
            }
            else if (isRoomLeader)
            {
                SetStatus(_lobbyManager.AreAllPlayersReady()
                    ? Loc.Get("room.all_ready")
                    : Loc.Get("room.waiting_ready"));
            }
            else
            {
                SetStatus(_lobbyManager.IsLocalPlayerReady()
                    ? Loc.Get("room.waiting_host")
                    : Loc.Get("room.press_ready"));
            }
        }

        private void HandleStartClicked()
        {
            if (_lobbyManager == null
                || !_lobbyManager.IsLocalRoomLeader()
                || _lobbyManager.GameStarted)
            {
                return;
            }

            StartRequested?.Invoke();
        }

        private void HandleReadyClicked()
        {
            if (_lobbyManager == null
                || _lobbyManager.GameStarted)
            {
                return;
            }

            _lobbyManager.RequestReadyState(!_lobbyManager.IsLocalPlayerReady());
        }

        private void HandleLeaveClicked()
        {
            LeaveRequested?.Invoke();
        }

        private void UnbindLobbyManager()
        {
            if (_lobbyManager == null)
                return;

            _lobbyManager.StateChanged -= HandleLobbyStateChanged;
            _lobbyManager.StartRejected -= HandleStartRejected;
            _lobbyManager = null;
        }

        private void HideLobbyControls()
        {
            SetControlState(startButton, false, false);
            SetControlState(readyButton, false, false);
            SetText(readyButtonLabel, Loc.Get("room.ready"));
        }

        private void ResetSlots()
        {
            if (playerSlots == null)
                return;

            foreach (RoomPlayerSlotView slot in playerSlots)
                slot?.ShowEmpty();
        }

        private void SetEntryVisible(bool isVisible)
        {
            if (entryObjects == null)
                return;

            foreach (GameObject entryObject in entryObjects)
                entryObject?.SetActive(isVisible);
        }

        private static void SetControlState(Button button, bool visible, bool interactable)
        {
            if (button == null)
                return;

            button.gameObject.SetActive(visible);
            button.interactable = interactable;
        }

        private static void SetText(Text target, string value)
        {
            if (target != null)
                target.text = value ?? string.Empty;
        }
    }
}
