using System.Collections.Generic;
using Base;
using Data.Models;
using Gameplay.Home;
using Gameplay.Items;
using Gameplay.Shop;
using Gameplay.UI;
using Network.Messages;
using Network.Photon;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Localizations;

namespace Gameplay
{
    /// <summary>
    /// Home scene: a small map where the player walks to NPCs (Play, Shop, Inventory, Warehouse, Fusion, Upgrade)
    /// instead of a button menu, plus the lobby. Each NPC opens its panel through <see cref="HomeWorldController"/>.
    /// The lobby lists open rooms and asks SurvivalsJourneyServer to create, join (by code) or quick-match a room.
    /// The backend answers with a join ticket; the client then joins the dedicated Fusion session as GameMode.Client.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeController : BaseBehaviour
    {
        [Header("World")]
        [SerializeField] private HomeWorldController world;
        [Tooltip("HUD trên map (tên, tiền, nút Tương tác); ẩn khi mở panel.")]
        [SerializeField] private GameObject hudRoot;
        [SerializeField] private Text characterText;
        [SerializeField] private Text statusText;

        [Header("Lobby")]
        [SerializeField] private GameObject lobbyRoot;
        [SerializeField] private RectTransform roomListContent;
        [SerializeField] private RoomListItemView roomItemTemplate;
        [SerializeField] private GameObject emptyListLabel;
        [SerializeField] private Button refreshButton;
        [SerializeField] private Button quickMatchButton;
        [SerializeField] private Button createButton;
        [SerializeField] private InputField roomCodeInput;
        [SerializeField] private Button joinButton;
        [SerializeField] private Button backButton;
        [SerializeField] private Text lobbyStatusText;
        [SerializeField, Min(1f)] private float refreshIntervalSeconds = 5f;

        [Header("Shop")]
        [SerializeField] private ShopPanelController shopPanel;
        [SerializeField] private InventoryPanelController inventoryPanel;
        [SerializeField] private EquipmentFusionPanelController fusionPanel;
        [SerializeField] private UpgradePanelController upgradePanel;
        [SerializeField] private WarehousePanelController warehousePanel;

        [Header("Room")]
        [SerializeField] private RoomPanelController roomPanel;
        [SerializeField] private ClientLauncher clientLauncher;
        [SerializeField] private string bootSceneName = "Boot";

        private readonly List<RoomListItemView> _roomItems = new List<RoomListItemView>();
        private SocialPanel _socialPanel;
        private ChatPanel _chatPanel;
        private Text _chatBadge;
        private Text _roomChatBadge;
        private LeaderboardPanel _leaderboardPanel;
        private RoomInviteToast _inviteToast;
        private LobbyPlayerMenu _playerMenu;
        private LanguagePicker _languagePicker;
        private Text _friendBadge;
        private bool _isInitialized;
        // Waiting for the backend ticket or inside a Fusion room: no other room request.
        private bool _isJoining;
        private float _nextRefreshAt;

        /// <summary>What a pending RejoinMatch request is for.</summary>
        private enum RejoinIntent
        {
            None,
            /// <summary>Quiet check when Home opens: a match still running is offered on the toast.</summary>
            Offer,
            /// <summary>Just dropped out of a match: go straight back in.</summary>
            Auto,
            /// <summary>The player pressed Join on the offer.</summary>
            Join
        }

        private const float RejoinRetrySeconds = 2f;
        private const float RejoinGiveUpSeconds = 20f;
        private RejoinIntent _rejoinIntent;
        // Auto rejoin while the backend link is still coming back: when to send again, and when to give up.
        private float _rejoinRetryAt = -1f;
        private float _rejoinGiveUpAt;
        private string _rejoinFallbackMessage;

        private void Start()
        {
            if (DedicatedServerLaunchOptions.IsDedicatedServerProcess)
            {
                enabled = false;
                return;
            }

            if (clientLauncher == null && FusionLauncher.Active != null)
                clientLauncher = FusionLauncher.Active.GetComponent<ClientLauncher>();

            if (!ValidateUiReferences())
                return;

            // Opened without logging in (Play pressed on Home): go through Boot and Auth first.
            if (GameServices == null || !NetworkManager.InGame)
            {
                SceneManager.LoadScene(bootSceneName);
                return;
            }

            world.FeatureRequested += OpenFeature;
            shopPanel.Closed += ShowWorld;
            inventoryPanel.Closed += ShowWorld;
            fusionPanel.Closed += ShowWorld;
            upgradePanel.Closed += ShowWorld;
            warehousePanel.Closed += ShowWorld;
            NetworkManager.OnCharacterItemsChanged += RefreshCharacterText;
            backButton.onClick.AddListener(CloseLobby);
            refreshButton.onClick.AddListener(RequestRoomList);
            quickMatchButton.onClick.AddListener(QuickMatch);
            createButton.onClick.AddListener(CreateRoom);
            joinButton.onClick.AddListener(JoinRoomFromInput);
            roomPanel.StartRequested += StartRoom;
            roomPanel.LeaveRequested += LeaveRoom;
            clientLauncher.SessionStarted += HandleSessionStarted;
            clientLauncher.SessionFailed += HandleSessionFailed;
            clientLauncher.SessionClosed += HandleSessionClosed;
            clientLauncher.LobbyManagerAvailable += HandleLobbyManagerAvailable;
            NetworkManager.OnRoomList += HandleRoomList;
            NetworkManager.OnRoomTicket += HandleRoomTicket;
            NetworkManager.OnRejoinTicket += HandleRejoinTicket;
            NetworkManager.OnReconnecting += HandleReconnecting;
            NetworkManager.OnReconnected += HandleReconnected;
            NetworkManager.OnDisconnected += HandleDisconnected;
            _isInitialized = true;
            SetupSocial();

            roomItemTemplate.gameObject.SetActive(false);
            CharacterPreview.Catalog = world.PlayerPrefabs;
            var character = NetworkManager.MyCharacter;
            world.SpawnPlayer(character != null ? (byte)character.Class : (byte)0, character?.Name);
            // Nhìn thấy những người chơi khác đang ở sảnh (cùng kênh trên server).
            world.RemotePlayerTapped += OpenPlayerMenu;
            gameObject.AddComponent<HomeLobbySync>().Init(NetworkManager, world, character != null ? character.Id : 0);
            RefreshCharacterText();
            // Nạp sẵn dữ liệu vật phẩm (Addressables) để mở shop/túi đồ không phải chờ.
            _ = ItemDatabase.LoadAsync();

            roomPanel.Hide();
            // Dropped out of a running match: straight back in with a new ticket.
            if (FusionLauncher.PendingRejoin)
            {
                FusionLauncher.PendingRejoin = false;
                _rejoinFallbackMessage = string.IsNullOrWhiteSpace(FusionLauncher.PendingMenuMessage)
                    ? Loc.Get("home.match_lost")
                    : FusionLauncher.PendingMenuMessage;
                FusionLauncher.PendingMenuMessage = null;
                OpenLobby();
                BeginAutoRejoin();
                return;
            }

            // A match we left (closed the game, lost the connection earlier) may still be running: offer it.
            if (NetworkManager.RejoinMatch())
                _rejoinIntent = RejoinIntent.Offer;

            // Set by FusionLauncher when a room session ended and Home was reloaded: back to the lobby.
            if (!string.IsNullOrWhiteSpace(FusionLauncher.PendingMenuMessage))
            {
                OpenLobby();
                SetLobbyStatus(FusionLauncher.PendingMenuMessage);
                FusionLauncher.PendingMenuMessage = null;
            }
            else
            {
                CloseLobby();
            }
        }

        private void Update()
        {
            if (_isInitialized && _rejoinRetryAt >= 0f && Time.unscaledTime >= _rejoinRetryAt)
                SendAutoRejoin();

            if (_isInitialized && lobbyRoot.activeSelf && !_isJoining && Time.unscaledTime >= _nextRefreshAt)
                RequestRoomList();
        }

        private void OnDestroy()
        {
            if (!_isInitialized)
                return;

            if (world != null)
            {
                world.FeatureRequested -= OpenFeature;
                world.RemotePlayerTapped -= OpenPlayerMenu;
            }
            if (NetworkManager != null)
            {
                NetworkManager.OnRoomInvite -= HandleRoomInvite;
                NetworkManager.OnFriendAction -= HandlePlayerMenuFriendAction;
            }
            if (GameServices != null && LanguageManager != null)
                LanguageManager.OnLanguageChanged -= HandleLanguageChanged;
            if (fusionPanel != null)
                fusionPanel.Closed -= ShowWorld;
            if (upgradePanel != null)
                upgradePanel.Closed -= ShowWorld;
            if (warehousePanel != null)
                warehousePanel.Closed -= ShowWorld;
            if (shopPanel != null)
                shopPanel.Closed -= ShowWorld;
            if (inventoryPanel != null)
                inventoryPanel.Closed -= ShowWorld;
            backButton?.onClick.RemoveListener(CloseLobby);
            refreshButton?.onClick.RemoveListener(RequestRoomList);
            quickMatchButton?.onClick.RemoveListener(QuickMatch);
            createButton?.onClick.RemoveListener(CreateRoom);
            joinButton?.onClick.RemoveListener(JoinRoomFromInput);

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

            if (GameServices != null && NetworkManager != null)
            {
                NetworkManager.OnRoomList -= HandleRoomList;
                NetworkManager.OnRoomTicket -= HandleRoomTicket;
                NetworkManager.OnRejoinTicket -= HandleRejoinTicket;
                NetworkManager.OnReconnecting -= HandleReconnecting;
                NetworkManager.OnReconnected -= HandleReconnected;
                NetworkManager.OnDisconnected -= HandleDisconnected;
                NetworkManager.OnCharacterItemsChanged -= RefreshCharacterText;
            }
        }

        private bool ValidateUiReferences()
        {
            if (world != null && hudRoot != null && characterText != null && statusText != null
                && shopPanel != null && inventoryPanel != null && fusionPanel != null && upgradePanel != null
                && warehousePanel != null
                && lobbyRoot != null && roomListContent != null && roomItemTemplate != null
                && refreshButton != null && quickMatchButton != null && createButton != null
                && roomCodeInput != null && joinButton != null && backButton != null && lobbyStatusText != null
                && roomPanel != null && clientLauncher != null)
            {
                return true;
            }

            Debug.LogError("[HomeController] Home UI or Fusion references are missing. Run Tools/Network/Setup Home Lobby.", this);
            return false;
        }

        private void OpenFeature(HomeFeature feature)
        {
            switch (feature)
            {
                case HomeFeature.Play:
                    OpenLobby();
                    return;
                case HomeFeature.Shop:
                    SetWorldActive(false);
                    shopPanel.Open();
                    return;
                case HomeFeature.Inventory:
                    SetWorldActive(false);
                    inventoryPanel.Open();
                    return;
                case HomeFeature.Warehouse:
                    SetWorldActive(false);
                    warehousePanel.Open();
                    return;
                case HomeFeature.Fusion:
                    SetWorldActive(false);
                    fusionPanel.Open();
                    return;
                case HomeFeature.Upgrade:
                    SetWorldActive(false);
                    upgradePanel.Open();
                    return;
            }
        }

        /// <summary>
        /// Leaderboard and friends: a runtime panel plus two buttons on the map HUD (top right), the friends one with a
        /// badge for requests received. A friend in a waiting room can be joined from the panel.
        /// </summary>
        private void SetupSocial()
        {
            var canvas = hudRoot.GetComponentInParent<Canvas>();
            if (canvas == null)
                return;

            Font font = characterText != null ? characterText.font : null;
            _socialPanel = SocialPanel.Create((RectTransform)canvas.rootCanvas.transform, font, NetworkManager);
            _socialPanel.Closed += ShowWorld;
            _socialPanel.JoinRoomRequested += JoinFriendRoom;
            _socialPanel.IncomingCountChanged += count =>
            {
                if (_friendBadge == null)
                    return;
                _friendBadge.transform.parent.gameObject.SetActive(count > 0);
                _friendBadge.text = count > 9 ? "9+" : count.ToString();
            };

            _leaderboardPanel = LeaderboardPanel.Create((RectTransform)canvas.rootCanvas.transform, font, NetworkManager);
            _leaderboardPanel.Closed += ShowWorld;
            CreateCornerButton(hudRoot.transform, Loc.Get("home.leaderboard"), new Vector2(-40f, -40f), font, () =>
            {
                SetWorldActive(false);
                _leaderboardPanel.Open();
            });
            Button friends = CreateCornerButton(hudRoot.transform, Loc.Get("home.friends"), new Vector2(-40f, -130f), font,
                () => OpenSocial(SocialPanel.Tab.Friends));
            _friendBadge = CreateBadge(friends.transform, font);

            // Lobby chat: world channel + private messages with friends, with an unread badge.
            _chatPanel = ChatPanel.Create((RectTransform)canvas.rootCanvas.transform, font, NetworkManager);
            _chatPanel.Closed += ShowWorld;
            Button chat = CreateCornerButton(hudRoot.transform, Loc.Get("home.chat"), new Vector2(-40f, -220f), font, OpenChat);
            _chatBadge = CreateBadge(chat.transform, font);
            // Also in the waiting room, left of "Mời bạn": chat while waiting for the match.
            if (roomPanel.LobbyRoot != null)
            {
                Button roomChat = CreateCornerButton(roomPanel.LobbyRoot, Loc.Get("home.chat"), new Vector2(-280f, -40f), font, () => _chatPanel.Open(ChatTab.Room));
                _roomChatBadge = CreateBadge(roomChat.transform, font);
            }

            _chatPanel.UnreadChanged += count =>
            {
                foreach (Text badge in new[] { _chatBadge, _roomChatBadge })
                {
                    if (badge == null)
                        continue;
                    badge.transform.parent.gameObject.SetActive(count > 0);
                    badge.text = count > 9 ? "9+" : count.ToString();
                }
            };
            _socialPanel.PrivateChatRequested += (id, name) =>
            {
                _socialPanel.gameObject.SetActive(false);
                SetWorldActive(false);
                _chatPanel.OpenPrivate(id, name);
            };
            _socialPanel.RefreshFriends();

            // In the waiting room: invite online friends.
            if (roomPanel.LobbyRoot != null)
                CreateCornerButton(roomPanel.LobbyRoot, Loc.Get("home.invite"), new Vector2(-40f, -40f), font, () => _socialPanel.Open(SocialPanel.Tab.Invite));

            _inviteToast = RoomInviteToast.Create((RectTransform)canvas.rootCanvas.transform, font);
            _inviteToast.Accepted += JoinFriendRoom;
            _inviteToast.RejoinAccepted += RejoinFromOffer;
            NetworkManager.OnRoomInvite += HandleRoomInvite;

            // Chạm vào người khác ở sảnh: thẻ Kết bạn / Nhắn.
            _playerMenu = LobbyPlayerMenu.Create((RectTransform)canvas.rootCanvas.transform, font);
            _playerMenu.Closed += ShowWorld;
            _playerMenu.AddFriendRequested += info =>
            {
                if (info != null && !NetworkManager.SendFriendRequest(info.Id))
                    _playerMenu.SetStatus(Loc.Get("home.player_send_failed"));
            };
            _playerMenu.MessageRequested += info =>
            {
                if (info == null)
                    return;
                _playerMenu.Hide();
                _chatPanel.OpenPrivate(info.Id, info.Name);
            };
            NetworkManager.OnFriendAction += HandlePlayerMenuFriendAction;

            // Đổi ngôn ngữ: nút trên HUD (dưới "Trò chuyện") mở bảng chọn.
            _languagePicker = LanguagePicker.Create((RectTransform)canvas.rootCanvas.transform, font);
            _languagePicker.Closed += ShowWorld;
            CreateCornerButton(hudRoot.transform, Loc.Get("settings.language"), new Vector2(-40f, -310f), font, () =>
            {
                SetWorldActive(false);
                _languagePicker.Open();
            });
            LanguageManager.OnLanguageChanged += HandleLanguageChanged;

            // Đăng xuất: ngắt hẳn phiên (không tự kết nối lại) rồi về Boot -> màn đăng nhập.
            CreateCornerButton(hudRoot.transform, Loc.Get("home.logout"), new Vector2(-40f, -400f), font, () =>
            {
                NetworkManager.OnDisconnected -= HandleDisconnected;
                NetworkManager.Disconnect();
                HandleDisconnected();
            });

            // Nhãn cố định của các panel vừa dựng bằng code cũng đổi theo ngôn ngữ.
            SceneTextLocalizer.Localize(canvas.rootCanvas.gameObject);
        }

        private void HandleLanguageChanged(Language language)
        {
            RefreshCharacterText();
        }

        private void OpenPlayerMenu(LobbyPlayerInfo info)
        {
            if (_playerMenu == null || info == null)
                return;

            SetWorldActive(false);
            _playerMenu.Show(info);
        }

        /// <summary>Kết quả "Kết bạn" bấm trên thẻ người chơi ở sảnh.</summary>
        private void HandlePlayerMenuFriendAction(Network.MessageTag tag, FriendActionResult result)
        {
            if (tag != Network.MessageTag.SendFriendRequest || _playerMenu == null || _playerMenu.CurrentId == 0)
                return;

            _playerMenu.SetStatus(result.Success
                ? Loc.Get("social.request_sent")
                : string.Join("\n", result.Messages ?? System.Array.Empty<string>()));
        }

        private void OpenChat()
        {
            SetWorldActive(false);
            _chatPanel.Open();
        }

        private void OpenSocial(SocialPanel.Tab tab)
        {
            SetWorldActive(false);
            _socialPanel.Open(tab);
        }

        /// <summary>A friend invites us: shown on Home only (not while joining or inside a room).</summary>
        private void HandleRoomInvite(RoomInviteMessage invite)
        {
            if (!_isJoining && _inviteToast != null)
                _inviteToast.Show(invite.FromName, invite.Code);
        }

        private static Button CreateCornerButton(Transform parent, string label, Vector2 position, Font font, System.Action clicked)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            rect.sizeDelta = new Vector2(220f, 76f);
            rect.anchoredPosition = position;
            var image = go.GetComponent<Image>();
            image.sprite = UnityEngine.Resources.Load<Sprite>("atlas/btn_retreat_270x89");
            image.color = image.sprite != null ? Color.white : new Color(0.55f, 0.35f, 0.15f);
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(() => clicked?.Invoke());
            ButtonFeedback.Attach(button);

            var text = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(rect, false);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            text.font = font != null ? font : UnityEngine.Resources.Load<Font>("Fonts/Bitter-Medium");
            text.fontSize = 28;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(1f, 0.94f, 0.82f);
            text.raycastTarget = false;
            text.text = label;
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return button;
        }

        /// <summary>Red dot with the number of friend requests received, hidden while there are none.</summary>
        private static Text CreateBadge(Transform button, Font font)
        {
            var dot = new GameObject("Badge", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            dot.SetParent(button, false);
            dot.anchorMin = dot.anchorMax = new Vector2(1f, 1f);
            dot.sizeDelta = new Vector2(40f, 40f);
            dot.anchoredPosition = new Vector2(-6f, -6f);
            var image = dot.GetComponent<Image>();
            image.sprite = UiFx.Glow;
            image.color = new Color(0.95f, 0.2f, 0.15f);
            image.raycastTarget = false;
            var text = new GameObject("Count", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(dot, false);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            text.font = font != null ? font : UnityEngine.Resources.Load<Font>("Fonts/Bitter-Medium");
            text.fontSize = 22;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            dot.gameObject.SetActive(false);
            return text;
        }

        /// <summary>From the friends list: open the lobby and join the friend's waiting room by its code.</summary>
        private void JoinFriendRoom(string code)
        {
            if (_isJoining)
                return;

            _socialPanel.gameObject.SetActive(false);
            OpenLobby();
            roomCodeInput.text = code;
            JoinRoom(code);
        }

        private void ShowWorld()
        {
            if (!lobbyRoot.activeSelf)
                SetWorldActive(true);
            RefreshCharacterText();
        }

        /// <summary>Map nhận input và HUD hiện khi không có panel nào mở.</summary>
        private void SetWorldActive(bool active)
        {
            hudRoot.SetActive(active);
            world.InputEnabled = active;
        }

        private void RefreshCharacterText()
        {
            var character = NetworkManager.MyCharacter;
            // Portrait + name + HP/MP bars in the top-left box; the character Text itself stays empty.
            characterText.text = string.Empty;
            HomePlayerCard.For(characterText).Show(character?.Name, character != null ? (byte)character.Class : (byte)0);
            // Coin and diamond icons on the line under the card.
            var currencyRow = CurrencyRow.Below(characterText);
            if (character != null)
                currencyRow.SetBalance(character.Gold, character.Gem);
            else
                currencyRow.Clear();
        }

        private void OpenLobby()
        {
            SetWorldActive(false);
            lobbyRoot.SetActive(true);
            SetStatus(string.Empty);
            RequestRoomList();
        }

        private void CloseLobby()
        {
            if (_isJoining)
                return;

            lobbyRoot.SetActive(false);
            SetWorldActive(true);
        }

        private void RequestRoomList()
        {
            _nextRefreshAt = Time.unscaledTime + refreshIntervalSeconds;
            NetworkManager.ListRooms();
        }

        private void HandleRoomList(RoomInfo[] rooms)
        {
            foreach (RoomListItemView item in _roomItems)
            {
                if (item != null)
                    Destroy(item.gameObject);
            }

            _roomItems.Clear();
            foreach (RoomInfo room in rooms)
            {
                RoomListItemView item = Instantiate(roomItemTemplate, roomListContent);
                item.gameObject.SetActive(true);
                item.Bind(room, JoinRoom);
                _roomItems.Add(item);
            }

            if (emptyListLabel != null)
                emptyListLabel.SetActive(rooms.Length == 0);
        }

        private void QuickMatch()
        {
            SendRoomRequest(NetworkManager.QuickMatch(), Loc.Get("lobby.finding"));
        }

        private void CreateRoom()
        {
            SendRoomRequest(NetworkManager.CreateRoom(), Loc.Get("lobby.creating"));
        }

        private void JoinRoomFromInput()
        {
            JoinRoom(roomCodeInput.text);
        }

        private void JoinRoom(string roomCode)
        {
            roomCode = string.IsNullOrWhiteSpace(roomCode) ? string.Empty : roomCode.Trim();
            if (!IsValidRoomCode(roomCode))
            {
                SetLobbyStatus(Loc.Get("lobby.invalid_code"));
                return;
            }

            SendRoomRequest(NetworkManager.JoinRoom(roomCode), Loc.Get("lobby.joining_code", roomCode));
        }

        private void SendRoomRequest(bool sent, string busyStatus)
        {
            if (_isJoining)
                return;

            if (!sent)
            {
                SetLobbyStatus(Loc.Get(NetworkManager.IsReady ? "lobby.busy" : "common.not_connected"));
                return;
            }

            _isJoining = true;
            SetLobbyInteractable(false);
            SetLobbyStatus(busyStatus);
        }

        private void HandleRoomTicket(RoomTicketResult result)
        {
            if (!_isJoining)
                return;

            if (!result.Success)
            {
                ResetToLobby(result.Messages != null && result.Messages.Length > 0
                    ? result.Messages[0]
                    : Loc.Get("lobby.join_failed"));
                return;
            }

            JoinWithTicket(result, Loc.Get("lobby.joining_code", result.Code));
        }

        /// <summary>
        /// Joins the dedicated Fusion session the ticket opens. For a match that is already running, the server
        /// hands our character back to us and Fusion loads the match scene directly.
        /// </summary>
        private void JoinWithTicket(RoomTicketResult result, string status)
        {
            _chatPanel?.SetRoom(result.Code);
            roomCodeInput.text = result.Code;
            roomPanel.Prepare(result.Code);
            roomPanel.SetWaitingStatus(status);
            if (clientLauncher.IsRunning || !clientLauncher.JoinDedicatedRoom(result.Code, result.Region, result.Ticket))
                ResetToLobby(string.IsNullOrWhiteSpace(clientLauncher.LastError) ? Loc.Get("lobby.join_failed") : clientLauncher.LastError);
        }

        private void BeginAutoRejoin()
        {
            _isJoining = true;
            SetLobbyInteractable(false);
            SetLobbyStatus(Loc.Get("lobby.rejoining_auto"));
            _rejoinGiveUpAt = Time.unscaledTime + RejoinGiveUpSeconds;
            SendAutoRejoin();
        }

        /// <summary>The backend link may still be reconnecting right after a drop: try again for a little while.</summary>
        private void SendAutoRejoin()
        {
            _rejoinRetryAt = -1f;
            if (NetworkManager.RejoinMatch())
            {
                _rejoinIntent = RejoinIntent.Auto;
                return;
            }

            if (Time.unscaledTime < _rejoinGiveUpAt)
            {
                _rejoinRetryAt = Time.unscaledTime + RejoinRetrySeconds;
                return;
            }

            ResetToLobby(_rejoinFallbackMessage);
        }

        /// <summary>Join pressed on the "match still running" toast: ask for a fresh ticket and go in.</summary>
        private void RejoinFromOffer()
        {
            if (_isJoining)
                return;

            _socialPanel?.gameObject.SetActive(false);
            OpenLobby();
            if (!NetworkManager.RejoinMatch())
            {
                SetLobbyStatus(Loc.Get(NetworkManager.IsReady ? "lobby.busy" : "common.not_connected"));
                return;
            }

            _rejoinIntent = RejoinIntent.Join;
            _isJoining = true;
            SetLobbyInteractable(false);
            SetLobbyStatus(Loc.Get("lobby.rejoining"));
        }

        private void HandleRejoinTicket(RoomTicketResult result)
        {
            RejoinIntent intent = _rejoinIntent;
            _rejoinIntent = RejoinIntent.None;
            if (intent == RejoinIntent.None)
                return;

            if (intent == RejoinIntent.Offer)
            {
                // Quiet check: nothing to offer, or the player is already busy with another room.
                if (result.Success && !_isJoining && _inviteToast != null)
                    _inviteToast.ShowRejoin(result.Code);
                return;
            }

            if (!result.Success)
            {
                // The match is over (or its server is gone) while we were away.
                string message = result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : Loc.Get("lobby.rejoin_failed");
                ResetToLobby(intent == RejoinIntent.Auto ? $"{_rejoinFallbackMessage} {message}." : message);
                return;
            }

            JoinWithTicket(result, Loc.Get("lobby.rejoining_code", result.Code));
        }

        private void StartRoom()
        {
            if (!clientLauncher.RequestMatchStart())
                roomPanel.SetWaitingStatus(clientLauncher.LastError);
        }

        /// <summary>Leaving shuts the Fusion client down; FusionLauncher then reloads Home (back to the lobby).</summary>
        private void LeaveRoom()
        {
            if (clientLauncher.IsRunning)
            {
                clientLauncher.Shutdown();
                return;
            }

            ResetToLobby(Loc.Get("lobby.left"));
        }

        private void HandleSessionStarted(string roomCode)
        {
            roomPanel.SetWaitingStatus(Loc.Get("lobby.waiting_host_start", roomCode));
        }

        private void HandleSessionFailed(string message)
        {
            ResetToLobby(string.IsNullOrWhiteSpace(message) ? Loc.Get("lobby.connect_room_failed") : message);
        }

        private void HandleSessionClosed(string message)
        {
            ResetToLobby(string.IsNullOrWhiteSpace(message) ? Loc.Get("lobby.session_ended") : message);
        }

        private void HandleLobbyManagerAvailable(LobbyManager lobbyManager)
        {
            roomPanel.Bind(lobbyManager);
        }

        private void HandleReconnecting(int attempt)
        {
            SetStatus(Loc.Get(TextKeys.ConnectReconnecting, attempt));
            SetLobbyStatus(Loc.Get(TextKeys.ConnectReconnecting, attempt));
        }

        private void HandleReconnected(bool resumed)
        {
            if (!resumed)
            {
                // The backend no longer has this session: log in again.
                HandleDisconnected();
                return;
            }

            SetStatus(string.Empty);
            SetLobbyStatus(string.Empty);
        }

        private void HandleDisconnected()
        {
            if (clientLauncher != null && clientLauncher.IsRunning)
                clientLauncher.Shutdown();

            SceneManager.LoadScene(bootSceneName);
        }

        private void ResetToLobby(string message)
        {
            _isJoining = false;
            _chatPanel?.SetRoom(null);
            roomPanel.Hide();
            SetWorldActive(false);
            lobbyRoot.SetActive(true);
            SetLobbyInteractable(true);
            SetLobbyStatus(message);
            RequestRoomList();
        }

        private void SetLobbyInteractable(bool interactable)
        {
            refreshButton.interactable = interactable;
            quickMatchButton.interactable = interactable;
            createButton.interactable = interactable;
            joinButton.interactable = interactable;
            backButton.interactable = interactable;
            roomCodeInput.interactable = interactable;
            foreach (RoomListItemView item in _roomItems)
            {
                if (item != null)
                    item.gameObject.SetActive(interactable);
            }
        }

        private void SetStatus(string message)
        {
            statusText.text = message ?? string.Empty;
        }

        private void SetLobbyStatus(string message)
        {
            lobbyStatusText.text = message ?? string.Empty;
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
