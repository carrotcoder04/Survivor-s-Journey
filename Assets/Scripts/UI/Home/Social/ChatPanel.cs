using System;
using System.Collections.Generic;
using Network;
using Network.Messages;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>The three chat channels outside a match, one tab each in <see cref="ChatPanel"/>.</summary>
    public enum ChatTab
    {
        /// <summary>Everybody online.</summary>
        World,

        /// <summary>The players of the room we are in (waiting room or match).</summary>
        Room,

        /// <summary>Private conversations with friends.</summary>
        Private
    }

    /// <summary>
    /// Home's chat, split in three tabs that each keep their own messages:
    /// - "Thế giới": the world channel everybody online sees;
    /// - "Phòng": the players of the room we are in (waiting room or running match);
    /// - "Riêng": private conversations with friends, a list of conversations on the left and the selected one on the
    ///   right. Tapping a name in the other tabs, or "Nhắn" in the friends panel (<see cref="OpenPrivate"/>), opens it.
    /// Each tab shows how many messages arrived while it was not on screen; the total feeds the Home badges.
    /// Messages come from SurvivalsJourneyServer through <see cref="NetworkManager"/> (recent history, then live); the
    /// backend cleans and rate-limits them and lines are shown as plain text. Built at runtime on the Home canvas,
    /// styled like <see cref="SocialPanel"/>, inside the safe area.
    /// </summary>
    public sealed class ChatPanel : MonoBehaviour
    {
        private const string PanelSpritePath = "texture/largeui/UI_TXNewComer_BG";
        private const string ButtonSpritePath = "atlas/btn_retreat_270x89";
        private const string InsetSpritePath = "atlas/UI_PromptBG";
        private const string InputSpritePath = "atlas/UI_PromptBG_0";
        private const string CloseSpritePath = "atlas/btn_menuClose_46x46";
        private const int MaxLines = 100;
        private const int MaxLength = 120;
        private const float PanelWidth = 1400f;
        private const float ConversationListWidth = 360f;
        // Width a line wraps at: the list minus margins, viewport and line padding.
        private const float WideTextWidth = PanelWidth - 200f;
        private const float NarrowTextWidth = WideTextWidth - ConversationListWidth - 16f;

        private static readonly Color TextColor = new Color(1f, 0.94f, 0.82f);
        private static readonly Color QuietColor = new Color(1f, 0.94f, 0.82f, 0.6f);
        private static readonly Color AccentColor = new Color(1f, 0.82f, 0.4f);
        private static readonly Color TabIdle = new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color TabActive = Color.white;
        private const string OtherNameColor = "8fd3ff";
        private const string MyNameColor = "ffd166";
        private const string BodyColor = "fff0d1";

        private NetworkManager _network;
        private Font _font;
        private ChatTab _tab = ChatTab.World;
        private InputField _input;
        private Text _statusText;
        private Text _headerText;
        private bool _historyRequested;
        private readonly HashSet<long> _seen = new HashSet<long>();

        // One view per tab.
        private readonly Dictionary<ChatTab, TabButton> _tabButtons = new Dictionary<ChatTab, TabButton>();
        private readonly Dictionary<ChatTab, int> _unread = new Dictionary<ChatTab, int>
        {
            [ChatTab.World] = 0,
            [ChatTab.Room] = 0,
            [ChatTab.Private] = 0
        };

        private MessageList _worldList;
        private MessageList _roomList;
        private MessageList _privateList;
        private RectTransform _privateView;
        private RectTransform _conversationContent;
        private Text _privateEmpty;

        // Room channel: the room the shown messages belong to (they are cleared when the room changes).
        private string _roomCode;

        // Private conversations by friend id, most recent first in the list.
        private readonly Dictionary<int, Conversation> _conversations = new Dictionary<int, Conversation>();
        private readonly List<Conversation> _conversationOrder = new List<Conversation>();
        private Conversation _selected;

        public event Action Closed;

        /// <summary>Messages from others not seen yet, all tabs together (badge on the Home buttons).</summary>
        public event Action<int> UnreadChanged;

        public static ChatPanel Create(RectTransform canvasRoot, Font font, NetworkManager network)
        {
            var root = new GameObject("ChatPanel", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(canvasRoot, false);
            Stretch(root);
            var panel = root.gameObject.AddComponent<ChatPanel>();
            panel._network = network;
            panel._font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            panel.Build(root);
            panel.Subscribe();
            root.gameObject.SetActive(false);
            // History right away, so lines received before the first open are there and counted.
            panel.RequestHistory();
            return panel;
        }

        /// <summary>Opens on the last tab used.</summary>
        public void Open() => Open(_tab);

        public void Open(ChatTab tab)
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            SetStatus(string.Empty);
            RequestHistory();
            ShowTab(tab);
            _input.ActivateInputField();
        }

        /// <summary>Opens the private conversation with a friend.</summary>
        public void OpenPrivate(int characterId, string name)
        {
            Select(GetConversation(characterId, name));
            Open(ChatTab.Private);
        }

        /// <summary>
        /// The room we are in now (null when we left it). Room messages of another room are cleared.
        /// Home calls it when joining or leaving a waiting room.
        /// </summary>
        public void SetRoom(string code)
        {
            code = string.IsNullOrEmpty(code) ? null : code;
            if (code == _roomCode)
                return;

            _roomCode = code;
            _roomList.Clear();
            SetUnread(ChatTab.Room, 0);
            RefreshHeader();
        }

        public void Close()
        {
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
                Close();
        }

        private void OnDestroy()
        {
            if (_network == null)
                return;

            _network.OnChatMessage -= HandleMessage;
            _network.OnChatHistory -= HandleHistory;
            _network.OnChatSendResult -= HandleSendResult;
        }

        private void Subscribe()
        {
            if (_network == null)
                return;

            _network.OnChatMessage += HandleMessage;
            _network.OnChatHistory += HandleHistory;
            _network.OnChatSendResult += HandleSendResult;
        }

        private void RequestHistory()
        {
            if (!_historyRequested && _network != null)
                _historyRequested = _network.RequestChatHistory();
        }

        // ---------------------------------------------------------------- incoming

        private void HandleHistory(ChatMessage[] messages)
        {
            foreach (ChatMessage message in messages)
                Route(message, false);
            ScrollActiveToBottom();
        }

        private void HandleMessage(ChatMessage message)
        {
            Route(message, true);
            ScrollActiveToBottom();
        }

        private void HandleSendResult(ChatSendResult result)
        {
            SetStatus(result.Success
                ? string.Empty
                : result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : "Không gửi được tin nhắn.");
        }

        /// <summary>Puts a message in its tab (once per id); <paramref name="live"/> messages from others count as unread.</summary>
        private void Route(ChatMessage message, bool live)
        {
            if (message == null || !_seen.Add(message.Id))
                return;

            bool fromOther = message.FromId != MyId;
            switch (message.Channel)
            {
                case ChatChannel.Room:
                    // A message of another room means we moved: start this room's list fresh.
                    if (!string.IsNullOrEmpty(message.ToName) && message.ToName != _roomCode)
                        SetRoom(message.ToName);
                    _roomList.Add(this, BuildLine(message, true));
                    if (live && fromOther && !IsShowing(ChatTab.Room))
                        SetUnread(ChatTab.Room, _unread[ChatTab.Room] + 1);
                    break;

                case ChatChannel.Private:
                {
                    bool mine = message.FromId == MyId;
                    Conversation conversation = GetConversation(mine ? message.ToId : message.FromId, mine ? message.ToName : message.FromName);
                    conversation.Messages.Add(message);
                    if (conversation.Messages.Count > MaxLines)
                        conversation.Messages.RemoveAt(0);
                    BumpConversation(conversation);
                    if (conversation == _selected)
                        _privateList.Add(this, BuildLine(message, false));
                    else if (live && fromOther)
                        conversation.Unread++;
                    if (live && fromOther && !IsShowing(ChatTab.Private))
                        SetUnread(ChatTab.Private, _unread[ChatTab.Private] + 1);
                    RefreshConversations();
                    break;
                }

                default:
                    _worldList.Add(this, BuildLine(message, true));
                    if (live && fromOther && !IsShowing(ChatTab.World))
                        SetUnread(ChatTab.World, _unread[ChatTab.World] + 1);
                    break;
            }
        }

        private bool IsShowing(ChatTab tab) => gameObject.activeSelf && _tab == tab;

        // ---------------------------------------------------------------- lines

        /// <summary>
        /// "HH:mm Name: text". In the world and room tabs, tapping someone else's line opens a private conversation
        /// with them (the backend accepts it only between friends).
        /// </summary>
        private GameObject BuildLine(ChatMessage message, bool canOpenPrivate)
        {
            bool mine = message.FromId == MyId;
            string time = DateTimeOffset.FromUnixTimeMilliseconds(message.SentAt).ToLocalTime().ToString("HH:mm");
            string name = $"<color=#{(mine ? MyNameColor : OtherNameColor)}><b>{(mine ? "Bạn" : Plain(message.FromName))}</b></color>";

            var line = new GameObject("Line", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            line.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            var button = line.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            int otherId = message.FromId;
            string otherName = message.FromName;
            button.interactable = canOpenPrivate && !mine && otherId > 0;
            if (button.interactable)
                button.onClick.AddListener(() => OpenPrivate(otherId, otherName));

            Text text = CreateText(line.transform, "Text", 26, TextColor, TextAnchor.UpperLeft);
            Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(10f, 2f);
            text.rectTransform.offsetMax = new Vector2(-10f, -2f);
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.text = $"<color=#ffffff80>{time}</color>  {name}: <color=#{BodyColor}>{Plain(message.Text)}</color>";

            float width = message.Channel == ChatChannel.Private ? NarrowTextWidth : WideTextWidth;
            TextGenerationSettings settings = text.GetGenerationSettings(new Vector2(width, 0f));
            float height = text.cachedTextGeneratorForLayout.GetPreferredHeight(text.text, settings) / Mathf.Max(0.01f, text.pixelsPerUnit);
            line.GetComponent<LayoutElement>().preferredHeight = Mathf.Max(38f, height + 8f);
            return line;
        }

        // ---------------------------------------------------------------- private conversations

        private Conversation GetConversation(int characterId, string name)
        {
            if (!_conversations.TryGetValue(characterId, out Conversation conversation))
            {
                conversation = new Conversation { Id = characterId, Name = name };
                _conversations[characterId] = conversation;
                _conversationOrder.Insert(0, conversation);
            }
            else if (!string.IsNullOrEmpty(name))
            {
                conversation.Name = name;
            }

            return conversation;
        }

        private void BumpConversation(Conversation conversation)
        {
            _conversationOrder.Remove(conversation);
            _conversationOrder.Insert(0, conversation);
        }

        private void Select(Conversation conversation)
        {
            _selected = conversation;
            _privateList.Clear();
            if (conversation != null)
            {
                conversation.Unread = 0;
                foreach (ChatMessage message in conversation.Messages)
                    _privateList.Add(this, BuildLine(message, false));
            }

            RefreshConversations();
            RefreshHeader();
            ScrollActiveToBottom();
        }

        /// <summary>The list on the left: one button per conversation, the selected one highlighted, unread counts.</summary>
        private void RefreshConversations()
        {
            if (_conversationContent == null)
                return;

            foreach (Transform child in _conversationContent)
                Destroy(child.gameObject);

            foreach (Conversation conversation in _conversationOrder)
            {
                Conversation captured = conversation;
                string label = Plain(conversation.Name) + (conversation.Unread > 0 ? $"  <color=#ff6b5a>({conversation.Unread})</color>" : string.Empty);
                Button button = AddButton(_conversationContent, label, () =>
                {
                    Select(captured);
                    _input.ActivateInputField();
                });
                button.GetComponent<Image>().color = conversation == _selected ? TabActive : TabIdle;
                button.gameObject.AddComponent<LayoutElement>().preferredHeight = 64f;
            }

            _privateEmpty.gameObject.SetActive(_selected == null);
        }

        // ---------------------------------------------------------------- tabs

        private void ShowTab(ChatTab tab)
        {
            _tab = tab;
            _worldList.Root.gameObject.SetActive(tab == ChatTab.World);
            _roomList.Root.gameObject.SetActive(tab == ChatTab.Room);
            _privateView.gameObject.SetActive(tab == ChatTab.Private);
            foreach (KeyValuePair<ChatTab, TabButton> pair in _tabButtons)
                pair.Value.Image.color = pair.Key == tab ? TabActive : TabIdle;

            if (tab == ChatTab.Private && _selected != null)
                _selected.Unread = 0;
            SetUnread(tab, 0);
            RefreshConversations();
            RefreshHeader();
            ScrollActiveToBottom();
        }

        private void RefreshHeader()
        {
            if (_headerText == null)
                return;

            switch (_tab)
            {
                case ChatTab.Room:
                    _headerText.text = _roomCode != null
                        ? $"Kênh phòng <b>{_roomCode}</b>: chỉ người trong phòng thấy"
                        : "Bạn chưa ở trong phòng nào. Vào một phòng chờ để trò chuyện với cả phòng.";
                    break;
                case ChatTab.Private:
                    _headerText.text = _selected != null
                        ? $"Đang nhắn riêng với <b>{Plain(_selected.Name)}</b>"
                        : "Tin nhắn riêng với bạn bè";
                    break;
                default:
                    _headerText.text = "Kênh thế giới: mọi người đang online đều thấy. Chạm vào tin của ai đó để nhắn riêng.";
                    break;
            }
        }

        private void SetUnread(ChatTab tab, int count)
        {
            if (_unread[tab] == count)
                return;

            _unread[tab] = count;
            if (_tabButtons.TryGetValue(tab, out TabButton button))
            {
                button.Badge.transform.parent.gameObject.SetActive(count > 0);
                button.Badge.text = count > 9 ? "9+" : count.ToString();
            }

            UnreadChanged?.Invoke(_unread[ChatTab.World] + _unread[ChatTab.Room] + _unread[ChatTab.Private]);
        }

        // ---------------------------------------------------------------- sending

        private void Send()
        {
            string text = _input.text != null ? _input.text.Trim() : string.Empty;
            if (text.Length == 0)
                return;

            bool sent;
            switch (_tab)
            {
                case ChatTab.Room:
                    if (_roomCode == null)
                    {
                        SetStatus("Bạn chưa ở trong phòng nào.");
                        return;
                    }

                    sent = _network.SendRoomChat(text);
                    break;
                case ChatTab.Private:
                    if (_selected == null)
                    {
                        SetStatus("Chọn một người bạn ở danh sách bên trái.");
                        return;
                    }

                    sent = _network.SendPrivateChat(_selected.Id, text);
                    break;
                default:
                    sent = _network.SendWorldChat(text);
                    break;
            }

            if (!sent)
            {
                SetStatus("Chưa kết nối tới server.");
                return;
            }

            _input.text = string.Empty;
            _input.ActivateInputField();
        }

        private int MyId => _network != null && _network.MyCharacter != null ? _network.MyCharacter.Id : 0;

        // ---------------------------------------------------------------- build

        private void Build(RectTransform root)
        {
            var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Image>();
            dim.rectTransform.SetParent(root, false);
            Stretch(dim.rectTransform);
            dim.color = new Color(0f, 0f, 0f, 0.65f);
            dim.GetComponent<Button>().transition = Selectable.Transition.None;
            dim.GetComponent<Button>().onClick.AddListener(Close);

            RectTransform safe = SafeArea.CreateContainer(root);
            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            panel.SetParent(safe, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(PanelWidth, 940f);
            var frame = panel.GetComponent<Image>();
            frame.sprite = UnityEngine.Resources.Load<Sprite>(PanelSpritePath);
            frame.type = frame.sprite != null && frame.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            frame.pixelsPerUnitMultiplier = 0.5f;
            frame.color = frame.sprite != null ? Color.white : new Color(0.25f, 0.18f, 0.12f, 0.98f);
            PanelPopIn.Attach(panel.gameObject);

            Text title = CreateText(panel, "Title", 40, AccentColor, TextAnchor.MiddleCenter);
            title.fontStyle = FontStyle.Bold;
            Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(160f, -150f), new Vector2(-160f, -70f));
            title.text = "Trò chuyện";

            var close = new GameObject("Close", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            close.SetParent(panel, false);
            close.anchorMin = close.anchorMax = new Vector2(1f, 1f);
            close.sizeDelta = new Vector2(72f, 72f);
            close.anchoredPosition = new Vector2(-70f, -110f);
            var closeImage = close.GetComponent<Image>();
            closeImage.sprite = UnityEngine.Resources.Load<Sprite>(CloseSpritePath);
            closeImage.preserveAspect = true;
            if (closeImage.sprite == null)
                closeImage.color = new Color(0.7f, 0.2f, 0.15f);
            close.GetComponent<Button>().onClick.AddListener(Close);
            ButtonFeedback.Attach(close.GetComponent<Button>());

            // Tabs under the title, each with its unread badge.
            AddTab(panel, ChatTab.World, "Thế giới", 0);
            AddTab(panel, ChatTab.Room, "Phòng", 1);
            AddTab(panel, ChatTab.Private, "Riêng", 2);

            _headerText = CreateText(panel, "Header", 24, QuietColor, TextAnchor.MiddleLeft);
            _headerText.supportRichText = true;
            Place(_headerText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(80f, -290f), new Vector2(-80f, -246f));

            // Body: the world and room lists fill it; the private view is a conversation list + the selected one.
            var body = new GameObject("Body", typeof(RectTransform)).GetComponent<RectTransform>();
            body.SetParent(panel, false);
            Place(body, Vector2.zero, Vector2.one, new Vector2(70f, 200f), new Vector2(-70f, -296f));
            _worldList = MessageList.Create(this, body, "World");
            _roomList = MessageList.Create(this, body, "Room");

            _privateView = new GameObject("Private", typeof(RectTransform)).GetComponent<RectTransform>();
            _privateView.SetParent(body, false);
            Stretch(_privateView);
            BuildConversationList(_privateView);
            var conversationBody = new GameObject("Conversation", typeof(RectTransform)).GetComponent<RectTransform>();
            conversationBody.SetParent(_privateView, false);
            Place(conversationBody, Vector2.zero, Vector2.one, new Vector2(ConversationListWidth + 16f, 0f), Vector2.zero);
            _privateList = MessageList.Create(this, conversationBody, "Messages");
            _privateEmpty = CreateText(conversationBody, "Empty", 26, QuietColor, TextAnchor.MiddleCenter);
            Stretch(_privateEmpty.rectTransform);
            _privateEmpty.horizontalOverflow = HorizontalWrapMode.Wrap;
            _privateEmpty.text = "Chọn một người ở bên trái, hoặc bấm \"Nhắn\" cạnh một người bạn trong danh sách Bạn bè.";

            // Input + send, then the status line under them.
            _input = AddInput(panel);
            Place((RectTransform)_input.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(70f, 116f), new Vector2(-300f, 186f));
            Button send = AddButton(panel, "Gửi", Send);
            Place((RectTransform)send.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-280f, 116f), new Vector2(-70f, 186f));

            _statusText = CreateText(panel, "Status", 24, new Color(1f, 0.6f, 0.5f), TextAnchor.MiddleCenter);
            Place(_statusText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(80f, 66f), new Vector2(-80f, 110f));

            ShowTab(ChatTab.World);
        }

        private void AddTab(RectTransform panel, ChatTab tab, string label, int index)
        {
            const float width = 240f;
            const float gap = 16f;
            Button button = AddButton(panel, label, () => ShowTab(tab));
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(width, 64f);
            rect.anchoredPosition = new Vector2((index - 1) * (width + gap), -170f);

            var dot = new GameObject("Badge", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            dot.SetParent(rect, false);
            dot.anchorMin = dot.anchorMax = new Vector2(1f, 1f);
            dot.sizeDelta = new Vector2(36f, 36f);
            dot.anchoredPosition = new Vector2(-6f, -6f);
            var dotImage = dot.GetComponent<Image>();
            dotImage.sprite = UiFx.Glow;
            dotImage.color = new Color(0.95f, 0.2f, 0.15f);
            dotImage.raycastTarget = false;
            Text count = CreateText(dot, "Count", 20, Color.white, TextAnchor.MiddleCenter);
            Stretch(count.rectTransform);
            count.fontStyle = FontStyle.Bold;
            dot.gameObject.SetActive(false);

            _tabButtons[tab] = new TabButton { Image = button.GetComponent<Image>(), Badge = count };
        }

        private void BuildConversationList(RectTransform parent)
        {
            var scrollObject = new GameObject("Conversations", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            var scrollRect = scrollObject.GetComponent<RectTransform>();
            scrollRect.SetParent(parent, false);
            Place(scrollRect, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(ConversationListWidth, 0f));
            StyleInset(scrollObject.GetComponent<Image>());

            RectTransform viewport = CreateViewport(scrollRect);
            _conversationContent = CreateContent(viewport, 6f);
            var scroll = scrollObject.GetComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = _conversationContent;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
        }

        private InputField AddInput(RectTransform parent)
        {
            var go = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(InputField));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = UnityEngine.Resources.Load<Sprite>(InputSpritePath);
            image.type = image.sprite != null && image.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.color = image.sprite != null ? Color.white : new Color(0f, 0f, 0f, 0.4f);

            Text text = CreateText(go.transform, "Text", 26, TextColor, TextAnchor.MiddleLeft);
            Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(20f, 0f);
            text.rectTransform.offsetMax = new Vector2(-20f, 0f);
            text.supportRichText = false;
            Text hint = CreateText(go.transform, "Placeholder", 26, QuietColor, TextAnchor.MiddleLeft);
            Stretch(hint.rectTransform);
            hint.rectTransform.offsetMin = new Vector2(20f, 0f);
            hint.rectTransform.offsetMax = new Vector2(-20f, 0f);
            hint.text = "Nhập tin nhắn...";
            hint.fontStyle = FontStyle.Italic;

            var input = go.GetComponent<InputField>();
            input.textComponent = text;
            input.placeholder = hint;
            input.characterLimit = MaxLength;
            input.lineType = InputField.LineType.SingleLine;
            // Enter (or Done on a phone keyboard) sends; tapping elsewhere keeps the draft.
            input.onEndEdit.AddListener(_ =>
            {
                TouchScreenKeyboard keyboard = input.touchScreenKeyboard;
                bool done = keyboard != null && keyboard.status == TouchScreenKeyboard.Status.Done;
                if (done || Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter))
                    Send();
            });
            return input;
        }

        private Button AddButton(Transform parent, string label, Action clicked)
        {
            var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = UnityEngine.Resources.Load<Sprite>(ButtonSpritePath);
            image.type = image.sprite != null && image.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.color = image.sprite != null ? Color.white : new Color(0.55f, 0.35f, 0.15f);
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(() => clicked?.Invoke());
            ButtonFeedback.Attach(button);
            Text text = CreateText(go.transform, "Label", 26, TextColor, TextAnchor.MiddleCenter);
            Stretch(text.rectTransform);
            text.supportRichText = true;
            text.text = label;
            return button;
        }

        private void ScrollActiveToBottom()
        {
            if (!gameObject.activeInHierarchy)
                return;

            switch (_tab)
            {
                case ChatTab.Room:
                    _roomList.ScrollToBottom();
                    break;
                case ChatTab.Private:
                    _privateList.ScrollToBottom();
                    break;
                default:
                    _worldList.ScrollToBottom();
                    break;
            }
        }

        private void SetStatus(string message)
        {
            _statusText.text = message ?? string.Empty;
        }

        /// <summary>Player text shown with rich text on: brackets would open tags, so they are dropped.</summary>
        private static string Plain(string text)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : text.Replace("<", string.Empty).Replace(">", string.Empty);
        }

        private static void StyleInset(Image inset)
        {
            inset.sprite = UnityEngine.Resources.Load<Sprite>(InsetSpritePath);
            inset.type = inset.sprite != null && inset.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            inset.color = inset.sprite != null ? Color.white : new Color(0f, 0f, 0f, 0.35f);
        }

        private static RectTransform CreateViewport(RectTransform scroll)
        {
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            viewport.SetParent(scroll, false);
            Stretch(viewport);
            viewport.offsetMin = new Vector2(12f, 12f);
            viewport.offsetMax = new Vector2(-12f, -12f);
            return viewport;
        }

        private static RectTransform CreateContent(RectTransform viewport, float spacing)
        {
            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter))
                .GetComponent<RectTransform>();
            content.SetParent(viewport, false);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return content;
        }

        private Text CreateText(Transform parent, string name, int size, Color color, TextAnchor alignment)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(parent, false);
            text.font = _font;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>A scrolling list of chat lines filling its parent, keeping the last <see cref="MaxLines"/>.</summary>
        private sealed class MessageList
        {
            public RectTransform Root;
            private RectTransform _content;
            private ScrollRect _scroll;
            private readonly List<GameObject> _lines = new List<GameObject>();

            public static MessageList Create(ChatPanel owner, RectTransform parent, string name)
            {
                var scrollObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ScrollRect));
                var rect = scrollObject.GetComponent<RectTransform>();
                rect.SetParent(parent, false);
                Stretch(rect);
                StyleInset(scrollObject.GetComponent<Image>());
                RectTransform viewport = CreateViewport(rect);
                var list = new MessageList
                {
                    Root = rect,
                    _content = CreateContent(viewport, 4f),
                    _scroll = scrollObject.GetComponent<ScrollRect>()
                };
                list._scroll.viewport = viewport;
                list._scroll.content = list._content;
                list._scroll.horizontal = false;
                list._scroll.movementType = ScrollRect.MovementType.Clamped;
                list._scroll.scrollSensitivity = 30f;
                return list;
            }

            public void Add(ChatPanel owner, GameObject line)
            {
                line.transform.SetParent(_content, false);
                _lines.Add(line);
                while (_lines.Count > MaxLines)
                {
                    Destroy(_lines[0]);
                    _lines.RemoveAt(0);
                }
            }

            public void Clear()
            {
                foreach (GameObject line in _lines)
                    Destroy(line);
                _lines.Clear();
            }

            public void ScrollToBottom()
            {
                if (!Root.gameObject.activeInHierarchy)
                    return;

                Canvas.ForceUpdateCanvases();
                _scroll.verticalNormalizedPosition = 0f;
            }
        }

        private sealed class Conversation
        {
            public int Id;
            public string Name;
            public int Unread;
            public readonly List<ChatMessage> Messages = new List<ChatMessage>();
        }

        private sealed class TabButton
        {
            public Image Image;
            public Text Badge;
        }
    }
}
