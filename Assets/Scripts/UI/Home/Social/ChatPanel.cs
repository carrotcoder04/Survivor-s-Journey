using System;
using System.Collections.Generic;
using Network;
using Network.Messages;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Home's chat: the world channel everybody online sees, and private messages with friends.
    /// Tap a line from someone to answer them privately; "Kênh chung" goes back to the world channel. The friends
    /// panel can open a private conversation directly (<see cref="OpenPrivate"/>). Messages come from
    /// SurvivalsJourneyServer through <see cref="NetworkManager"/> (recent history on open, then live); the backend
    /// cleans and rate-limits them. Lines are plain text (no rich text from players). Built at runtime on the Home
    /// canvas, styled like <see cref="SocialPanel"/>, inside the safe area.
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
        // Panel 1400 - list margins, viewport and line padding: the width a line wraps at.
        private const float ListTextWidth = 1200f;

        private static readonly Color TextColor = new Color(1f, 0.94f, 0.82f);
        private static readonly Color QuietColor = new Color(1f, 0.94f, 0.82f, 0.6f);
        private static readonly Color AccentColor = new Color(1f, 0.82f, 0.4f);
        private const string WorldNameColor = "8fd3ff";
        private const string MyNameColor = "ffd166";
        private const string PrivateColor = "ff9ef0";

        private NetworkManager _network;
        private Font _font;
        private RectTransform _content;
        private ScrollRect _scroll;
        private InputField _input;
        private Text _channelText;
        private Text _statusText;
        private Button _worldButton;
        private readonly List<GameObject> _lines = new List<GameObject>();
        private readonly HashSet<long> _seen = new HashSet<long>();
        private int _targetId;
        private string _targetName;
        private int _unread;
        private bool _historyRequested;

        public event Action Closed;

        /// <summary>Messages from others received while the panel was closed (badge on the Home button).</summary>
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

        /// <summary>Opens on the world channel (or the conversation already selected).</summary>
        public void Open()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            SetStatus(string.Empty);
            RequestHistory();
            SetUnread(0);
            RefreshChannel();
            ScrollToBottom();
            _input.ActivateInputField();
        }

        /// <summary>Opens a private conversation with a friend.</summary>
        public void OpenPrivate(int characterId, string name)
        {
            SetTarget(characterId, name);
            Open();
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
                AddLine(message);
            ScrollToBottom();
        }

        private void HandleMessage(ChatMessage message)
        {
            if (!AddLine(message))
                return;

            bool fromOther = message.FromId != MyId;
            if (!gameObject.activeSelf && fromOther)
                SetUnread(_unread + 1);
            if (gameObject.activeSelf)
                ScrollToBottom();
        }

        private void HandleSendResult(ChatSendResult result)
        {
            if (result.Success)
            {
                SetStatus(string.Empty);
                return;
            }

            SetStatus(result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : "Không gửi được tin nhắn.");
        }

        /// <summary>Adds one line (once per message id). Returns false for a message already shown.</summary>
        private bool AddLine(ChatMessage message)
        {
            if (message == null || !_seen.Add(message.Id))
                return false;

            int me = MyId;
            bool mine = message.FromId == me;
            bool isPrivate = message.Channel == ChatChannel.Private;
            string time = DateTimeOffset.FromUnixTimeMilliseconds(message.SentAt).ToLocalTime().ToString("HH:mm");
            string from = Colored(mine ? "Bạn" : Plain(message.FromName), mine ? MyNameColor : WorldNameColor);
            string head = isPrivate
                ? Colored(mine ? $"[Riêng] Bạn → {Plain(message.ToName)}" : $"[Riêng] {Plain(message.FromName)}", PrivateColor)
                : from;
            string body = $"<color=#{(isPrivate ? PrivateColor : "fff0d1")}>{Plain(message.Text)}</color>";

            // The other person of the line: tapping it answers them privately.
            int otherId = mine ? message.ToId : message.FromId;
            string otherName = mine ? message.ToName : message.FromName;
            bool canReply = otherId > 0 && otherId != me;

            var line = new GameObject("Line", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            line.transform.SetParent(_content, false);
            line.GetComponent<Image>().color = isPrivate ? new Color(1f, 0.4f, 0.9f, 0.08f) : new Color(0f, 0f, 0f, 0f);
            var button = line.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.interactable = canReply;
            if (canReply)
                button.onClick.AddListener(() => SetTarget(otherId, otherName));

            Text text = CreateText(line.transform, "Text", 26, TextColor, TextAnchor.UpperLeft);
            Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(10f, 2f);
            text.rectTransform.offsetMax = new Vector2(-10f, -2f);
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.text = $"<color=#ffffff80>{time}</color>  {head}: {body}";

            // Height of the wrapped text at the list width.
            float width = ListTextWidth;
            TextGenerationSettings settings = text.GetGenerationSettings(new Vector2(width, 0f));
            float height = text.cachedTextGeneratorForLayout.GetPreferredHeight(text.text, settings) / Mathf.Max(0.01f, text.pixelsPerUnit);
            line.GetComponent<LayoutElement>().preferredHeight = Mathf.Max(38f, height + 8f);

            _lines.Add(line);
            while (_lines.Count > MaxLines)
            {
                Destroy(_lines[0]);
                _lines.RemoveAt(0);
            }

            return true;
        }

        // ---------------------------------------------------------------- sending

        private void Send()
        {
            string text = _input.text != null ? _input.text.Trim() : string.Empty;
            if (text.Length == 0)
                return;

            bool sent = _targetId > 0 ? _network.SendPrivateChat(_targetId, text) : _network.SendWorldChat(text);
            if (!sent)
            {
                SetStatus("Chưa kết nối tới server.");
                return;
            }

            _input.text = string.Empty;
            _input.ActivateInputField();
        }

        private void SetTarget(int characterId, string name)
        {
            _targetId = characterId;
            _targetName = name;
            RefreshChannel();
            _input.ActivateInputField();
        }

        private void RefreshChannel()
        {
            _channelText.text = _targetId > 0
                ? $"Đang nhắn riêng với <b>{Plain(_targetName)}</b>"
                : "Kênh chung (mọi người đang online). Chạm vào tin của ai đó để nhắn riêng.";
            _worldButton.gameObject.SetActive(_targetId > 0);
        }

        private void SetUnread(int count)
        {
            if (_unread == count)
                return;

            _unread = count;
            UnreadChanged?.Invoke(count);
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
            panel.sizeDelta = new Vector2(1400f, 920f);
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

            // Channel line: who we are writing to, and a button back to the world channel.
            _channelText = CreateText(panel, "Channel", 26, TextColor, TextAnchor.MiddleLeft);
            _channelText.supportRichText = true;
            Place(_channelText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(80f, -220f), new Vector2(-330f, -160f));
            _worldButton = AddButton(panel, "Kênh chung", () => SetTarget(0, null));
            Place((RectTransform)_worldButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-310f, -222f), new Vector2(-80f, -160f));

            // Messages.
            var scrollObject = new GameObject("List", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            var scrollRect = scrollObject.GetComponent<RectTransform>();
            scrollRect.SetParent(panel, false);
            Place(scrollRect, Vector2.zero, Vector2.one, new Vector2(70f, 200f), new Vector2(-70f, -236f));
            var inset = scrollObject.GetComponent<Image>();
            inset.sprite = UnityEngine.Resources.Load<Sprite>(InsetSpritePath);
            inset.type = inset.sprite != null && inset.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            inset.color = inset.sprite != null ? Color.white : new Color(0f, 0f, 0f, 0.35f);

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            viewport.SetParent(scrollRect, false);
            Stretch(viewport);
            viewport.offsetMin = new Vector2(12f, 12f);
            viewport.offsetMax = new Vector2(-12f, -12f);

            _content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter))
                .GetComponent<RectTransform>();
            _content.SetParent(viewport, false);
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.offsetMin = Vector2.zero;
            _content.offsetMax = Vector2.zero;
            var layout = _content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            _content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scroll = scrollObject.GetComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 30f;

            // Input + send, then the status line under them.
            _input = AddInput(panel);
            Place((RectTransform)_input.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(70f, 116f), new Vector2(-300f, 186f));
            Button send = AddButton(panel, "Gửi", Send);
            Place((RectTransform)send.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-280f, 116f), new Vector2(-70f, 186f));

            _statusText = CreateText(panel, "Status", 24, new Color(1f, 0.6f, 0.5f), TextAnchor.MiddleCenter);
            Place(_statusText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(80f, 66f), new Vector2(-80f, 110f));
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

        private Button AddButton(RectTransform parent, string label, Action clicked)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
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
            text.text = label;
            return button;
        }

        private void ScrollToBottom()
        {
            if (_scroll == null || !gameObject.activeInHierarchy)
                return;

            Canvas.ForceUpdateCanvases();
            _scroll.verticalNormalizedPosition = 0f;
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

        private static string Colored(string text, string hex)
        {
            return $"<color=#{hex}><b>{text}</b></color>";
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
    }
}
