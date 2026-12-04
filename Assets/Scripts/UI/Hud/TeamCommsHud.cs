using System.Collections.Generic;
using Fusion;
using Network.Photon;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// Team communication HUD in a match:
    /// - a chat button with a speech-bubble icon (under the stats button, top left) opening a menu of pings (at our character), quick-chat lines
    ///   and a text box for a typed message;
    /// - keyboard: Enter opens the menu with the text box focused (Enter again sends), T opens the menu,
    ///   G pings "Đến đây" and H pings "Nguy hiểm" at the mouse, middle click pings "Đến đây";
    /// - pings show on the map as a pulsing ring with the sender's name, or as an arrow at the screen edge when off screen;
    /// - lines and typed messages pop up in a bubble over the sender's head;
    /// - a short feed on the left lists the messages, pings and teammates who lost the connection or came back.
    /// Everything sits in the safe area container of its own overlay canvas (pings and bubbles are clamped to it).
    /// While the text box has focus, game keys are blocked (<see cref="FusionInputCollector.KeyboardBlocked"/>).
    /// Sends go through <see cref="MatchDirector"/> (RequestPing / RequestQuickChat / RequestChat). Presentation only.
    /// </summary>
    public sealed class TeamCommsHud : MonoBehaviour
    {
        private const float ButtonSize = 84f;
        private static readonly Vector2 ButtonPosition = new Vector2(64f, -290f);
        private const float MenuWidth = 560f;
        private const float MenuPadding = 10f;
        private const float HeaderHeight = 38f;
        private const float RowHeight = 50f;
        private const float RowGap = 6f;
        private const float BubbleSeconds = 5f;
        private const float BubbleMaxWidth = 380f;
        private const float BubbleHeadGap = 0.35f;
        private const int FeedLines = 5;
        private const float FeedSeconds = 7f;
        private const float FeedFadeSeconds = 1f;
        private const float PingSeconds = 4f;
        private const float EdgeMargin = 80f;
        private const float RosterPollSeconds = 0.5f;
        private const string ButtonFramePath = "atlas/btn_spellEpt";

        private static readonly Color[] SlotColors =
        {
            new Color(0.35f, 0.75f, 1f),
            new Color(0.45f, 0.95f, 0.45f),
            new Color(1f, 0.7f, 0.3f),
            new Color(0.85f, 0.55f, 1f)
        };

        private static readonly Color SystemColor = new Color(0.8f, 0.8f, 0.8f);
        private static readonly Color MenuColor = new Color(0.07f, 0.06f, 0.09f, 0.92f);
        private static readonly Color RowColor = new Color(1f, 1f, 1f, 0.08f);
        private static readonly Color HeaderColor = new Color(1f, 0.82f, 0.3f);

        private Font _font;
        private RectTransform _root;
        private RectTransform _menu;
        private RectTransform _feedRoot;
        private RectTransform _pingLayer;
        private RectTransform _bubbleLayer;
        private InputField _chatInput;
        // The Enter that sends a message must not reopen the chat in the same frame.
        private int _menuClosedFrame = -1;
        private readonly List<Bubble> _bubbles = new List<Bubble>();
        private readonly List<FeedLine> _feed = new List<FeedLine>();
        private readonly List<PingMarker> _pings = new List<PingMarker>();
        private readonly Queue<float> _localSends = new Queue<float>();

        // Last roster seen, to announce teammates who drop out or come back.
        private readonly bool[] _knownOccupied = new bool[LobbyManager.MaxPlayers];
        private readonly bool[] _knownDisconnected = new bool[LobbyManager.MaxPlayers];
        private readonly string[] _knownNames = new string[LobbyManager.MaxPlayers];
        private bool _rosterPrimed;
        private float _nextRosterPoll;

        public static TeamCommsHud Ensure(Font font)
        {
            var existing = FindFirstObjectByType<TeamCommsHud>();
            if (existing != null)
                return existing;

            var canvasObject = new GameObject("TeamComms", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 14;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            var hud = canvasObject.AddComponent<TeamCommsHud>();
            hud._font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hud.Build(SafeArea.CreateContainer((RectTransform)canvasObject.transform));
            return hud;
        }

        private void OnEnable()
        {
            MatchDirector.PingReceived += HandlePing;
            MatchDirector.QuickChatReceived += HandleQuickChat;
            MatchDirector.ChatReceived += HandleChat;
        }

        private void OnDisable()
        {
            MatchDirector.PingReceived -= HandlePing;
            MatchDirector.QuickChatReceived -= HandleQuickChat;
            MatchDirector.ChatReceived -= HandleChat;
            FusionInputCollector.KeyboardBlocked = false;
        }

        // ---------------------------------------------------------------- build

        private void Build(RectTransform root)
        {
            _root = root;

            // Pings sit under everything else of this canvas.
            _pingLayer = new GameObject("Pings", typeof(RectTransform)).GetComponent<RectTransform>();
            _pingLayer.SetParent(root, false);
            Stretch(_pingLayer);

            // Chat bubbles over the heads, above the pings and under the feed and the menu.
            _bubbleLayer = new GameObject("Bubbles", typeof(RectTransform)).GetComponent<RectTransform>();
            _bubbleLayer.SetParent(root, false);
            Stretch(_bubbleLayer);

            _feedRoot = new GameObject("Feed", typeof(RectTransform)).GetComponent<RectTransform>();
            _feedRoot.SetParent(root, false);
            _feedRoot.anchorMin = _feedRoot.anchorMax = _feedRoot.pivot = new Vector2(0f, 1f);
            _feedRoot.anchoredPosition = new Vector2(22f, ButtonPosition.y - ButtonSize * 0.5f - 14f);
            _feedRoot.sizeDelta = new Vector2(620f, FeedLines * 40f);

            var button = new GameObject("CommsButton", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            button.SetParent(root, false);
            button.anchorMin = button.anchorMax = new Vector2(0f, 1f);
            button.sizeDelta = new Vector2(ButtonSize, ButtonSize);
            button.anchoredPosition = ButtonPosition;
            var frame = button.GetComponent<Image>();
            frame.sprite = UnityEngine.Resources.Load<Sprite>(ButtonFramePath);
            frame.color = frame.sprite != null ? Color.white : new Color(0.1f, 0.09f, 0.13f, 0.85f);
            button.GetComponent<Button>().onClick.AddListener(ToggleMenu);
            // Speech-bubble icon (three dots), the usual sign for chat.
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            icon.rectTransform.SetParent(button, false);
            icon.rectTransform.sizeDelta = new Vector2(ButtonSize * 0.56f, ButtonSize * 0.56f);
            icon.sprite = ChatIconSprite();
            icon.color = new Color(1f, 0.94f, 0.82f);
            icon.raycastTarget = false;

            BuildMenu(root);
            _menu.gameObject.SetActive(false);
        }

        /// <summary>
        /// Compact menu right of the button: three pings in one row, the quick lines in two columns, and a text box
        /// with a send button. About 460 units tall, so it stays inside the safe area on every landscape screen.
        /// </summary>
        private void BuildMenu(RectTransform root)
        {
            int quickRows = (MatchDirector.QuickMessages.Length + 1) / 2;
            float height = MenuPadding * 2f + HeaderHeight * 2f + RowHeight * (2 + quickRows) + RowGap * (1 + quickRows);
            _menu = new GameObject("CommsMenu", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            _menu.SetParent(root, false);
            _menu.anchorMin = _menu.anchorMax = _menu.pivot = new Vector2(0f, 1f);
            _menu.anchoredPosition = new Vector2(ButtonPosition.x + ButtonSize * 0.5f + 12f, ButtonPosition.y + ButtonSize * 0.5f);
            _menu.sizeDelta = new Vector2(MenuWidth, height);
            _menu.GetComponent<Image>().color = MenuColor;

            float inner = MenuWidth - MenuPadding * 2f;
            float y = -MenuPadding;
            AddHeader(y, Loc.Get("comms.ping_here"));
            y -= HeaderHeight;
            float third = (inner - RowGap * 2f) / 3f;
            TeamPingKind[] kinds = { TeamPingKind.Gather, TeamPingKind.Danger, TeamPingKind.Help };
            for (int index = 0; index < kinds.Length; index++)
            {
                TeamPingKind kind = kinds[index];
                AddCell(MenuPadding + index * (third + RowGap), y, third, PingLabel(kind), PingColor(kind), () => PingAtSelf(kind));
            }

            y -= RowHeight + RowGap;
            AddHeader(y, Loc.Get("comms.quick"));
            y -= HeaderHeight;
            float half = (inner - RowGap) / 2f;
            for (int index = 0; index < MatchDirector.QuickMessages.Length; index++)
            {
                int captured = index;
                float x = MenuPadding + (index % 2) * (half + RowGap);
                float rowY = y - (index / 2) * (RowHeight + RowGap);
                AddCell(x, rowY, half, MatchDirector.QuickMessageText(index), Color.white, () => SendQuickChat(captured));
            }

            y -= quickRows * (RowHeight + RowGap);
            BuildChatInput(y, inner);
        }

        private void AddHeader(float y, string title)
        {
            Text header = CreateText(_menu, "Header", 22, FontStyle.Bold, TextAnchor.MiddleLeft, HeaderColor);
            Place(header.rectTransform, MenuPadding + 4f, y, MenuWidth - MenuPadding * 2f, HeaderHeight);
            header.text = title;
        }

        private void AddCell(float x, float y, float width, string text, Color color, System.Action clicked)
        {
            var cell = new GameObject("Cell", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            cell.SetParent(_menu, false);
            Place(cell, x, y, width, RowHeight);
            cell.GetComponent<Image>().color = RowColor;
            cell.GetComponent<Button>().onClick.AddListener(() =>
            {
                _menu.gameObject.SetActive(false);
                clicked();
            });
            Text label = CreateText(cell, "Label", 22, FontStyle.Normal, TextAnchor.MiddleCenter, color);
            Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(6f, 0f);
            label.rectTransform.offsetMax = new Vector2(-6f, 0f);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 16;
            label.resizeTextMaxSize = 22;
            label.text = text;
        }

        /// <summary>Text box + "Gửi". Enter sends on PC; on phones the system keyboard opens when it is tapped.</summary>
        private void BuildChatInput(float y, float inner)
        {
            const float sendWidth = 110f;
            var box = new GameObject("ChatInput", typeof(RectTransform), typeof(Image), typeof(InputField)).GetComponent<RectTransform>();
            box.SetParent(_menu, false);
            Place(box, MenuPadding, y, inner - sendWidth - RowGap, RowHeight);
            box.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.14f);

            Text text = CreateText(box, "Text", 22, FontStyle.Normal, TextAnchor.MiddleLeft, Color.white);
            Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(12f, 0f);
            text.rectTransform.offsetMax = new Vector2(-12f, 0f);
            text.supportRichText = false;
            Destroy(text.GetComponent<Outline>());

            Text placeholder = CreateText(box, "Placeholder", 22, FontStyle.Italic, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.45f));
            Stretch(placeholder.rectTransform);
            placeholder.rectTransform.offsetMin = new Vector2(12f, 0f);
            placeholder.rectTransform.offsetMax = new Vector2(-12f, 0f);
            placeholder.text = Loc.Get("common.type_message");
            Destroy(placeholder.GetComponent<Outline>());

            _chatInput = box.GetComponent<InputField>();
            _chatInput.textComponent = text;
            _chatInput.placeholder = placeholder;
            _chatInput.characterLimit = MatchDirector.MaxChatLength;
            _chatInput.lineType = InputField.LineType.SingleLine;
            _chatInput.onEndEdit.AddListener(_ =>
            {
                // Enter (or Done on a phone keyboard) sends; losing focus (tap elsewhere) keeps the draft.
                TouchScreenKeyboard keyboard = _chatInput.touchScreenKeyboard;
                bool done = keyboard != null && keyboard.status == TouchScreenKeyboard.Status.Done;
                if (done || Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter))
                    SendTypedChat();
            });

            var send = new GameObject("Send", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            send.SetParent(_menu, false);
            Place(send, MenuPadding + inner - sendWidth, y, sendWidth, RowHeight);
            send.GetComponent<Image>().color = new Color(0.25f, 0.55f, 0.95f, 0.9f);
            send.GetComponent<Button>().onClick.AddListener(SendTypedChat);
            Text sendLabel = CreateText(send, "Label", 22, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            Stretch(sendLabel.rectTransform);
            sendLabel.text = Loc.Get("common.send");
        }

        /// <summary>Top-left placement inside the menu (y is negative, from the top edge).</summary>
        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        // ---------------------------------------------------------------- input

        private void Update()
        {
            MatchDirector director = MatchDirector.Active;
            bool inMatch = director != null && director.Object != null && director.Object.IsValid && !director.IsFinished;
            if (!inMatch)
            {
                if (_menu.gameObject.activeSelf)
                    _menu.gameObject.SetActive(false);
            }
            else if (IsChatFocused())
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                    CloseMenu();
            }
            else if (!IsTyping())
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                    OpenChat();
                if (Input.GetKeyDown(KeyCode.T))
                    ToggleMenu();
                if (Input.GetKeyDown(KeyCode.Escape) && _menu.gameObject.activeSelf)
                    CloseMenu();
                if (Input.GetKeyDown(KeyCode.G) || (Input.GetMouseButtonDown(2) && !IsPointerOverUi()))
                    PingAtMouse(TeamPingKind.Gather);
                if (Input.GetKeyDown(KeyCode.H))
                    PingAtMouse(TeamPingKind.Danger);
            }

            // Keys type into the text box instead of moving the character or casting.
            FusionInputCollector.KeyboardBlocked = IsChatFocused();

            if (Time.unscaledTime >= _nextRosterPoll)
            {
                _nextRosterPoll = Time.unscaledTime + RosterPollSeconds;
                PollRoster();
            }
        }

        private void LateUpdate()
        {
            UpdateFeed();
            UpdatePings();
            UpdateBubbles();
        }

        private void ToggleMenu()
        {
            MatchDirector director = MatchDirector.Active;
            bool open = !_menu.gameObject.activeSelf && director != null && !director.IsFinished;
            if (!open)
            {
                CloseMenu();
                return;
            }

            _menu.gameObject.SetActive(true);
            _menu.SetAsLastSibling();
        }

        private void CloseMenu()
        {
            if (IsChatFocused())
                _chatInput.DeactivateInputField();
            if (EventSystem.current != null && _chatInput != null && EventSystem.current.currentSelectedGameObject == _chatInput.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
            _menu.gameObject.SetActive(false);
            FusionInputCollector.KeyboardBlocked = false;
            _menuClosedFrame = Time.frameCount;
        }

        /// <summary>Opens the menu with the text box ready to type into.</summary>
        private void OpenChat()
        {
            MatchDirector director = MatchDirector.Active;
            if (director == null || director.IsFinished || Time.frameCount - _menuClosedFrame <= 1)
                return;

            _menu.gameObject.SetActive(true);
            _menu.SetAsLastSibling();
            _chatInput.Select();
            _chatInput.ActivateInputField();
        }

        private void SendTypedChat()
        {
            string text = MatchDirector.CleanChat(_chatInput.text);
            MatchDirector director = MatchDirector.Active;
            if (text.Length > 0 && director != null && TakeLocalBudget())
            {
                director.RequestChat(text);
                _chatInput.text = string.Empty;
            }

            CloseMenu();
        }

        private bool IsChatFocused()
        {
            return _chatInput != null && _chatInput.isFocused && _menu.gameObject.activeInHierarchy;
        }

        private void PingAtSelf(TeamPingKind kind)
        {
            PlayerProgression local = PlayerProgression.FindLocal();
            if (local != null)
                SendPing(local.transform.position, kind);
        }

        private void PingAtMouse(TeamPingKind kind)
        {
            Camera view = Camera.main;
            if (view == null)
                return;

            Vector3 screen = Input.mousePosition;
            screen.z = Mathf.Abs(view.transform.position.z);
            SendPing(view.ScreenToWorldPoint(screen), kind);
        }

        private void SendPing(Vector2 position, TeamPingKind kind)
        {
            MatchDirector director = MatchDirector.Active;
            if (director != null && TakeLocalBudget())
                director.RequestPing(position, kind);
        }

        private void SendQuickChat(int index)
        {
            MatchDirector director = MatchDirector.Active;
            if (director != null && TakeLocalBudget())
                director.RequestQuickChat(index);
        }

        /// <summary>Same budget as the server, so a spammed key gets a hint instead of being dropped silently.</summary>
        private bool TakeLocalBudget()
        {
            float now = Time.unscaledTime;
            while (_localSends.Count > 0 && now - _localSends.Peek() >= MatchDirector.CommsWindowSeconds)
                _localSends.Dequeue();

            if (_localSends.Count >= MatchDirector.CommsPerWindow)
            {
                AddFeed(Loc.Get("comms.slow_down"), SystemColor);
                return false;
            }

            _localSends.Enqueue(now);
            return true;
        }

        private static bool IsTyping()
        {
            EventSystem events = EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            InputField field = selected != null ? selected.GetComponent<InputField>() : null;
            return field != null && field.isFocused;
        }

        private static bool IsPointerOverUi()
        {
            EventSystem events = EventSystem.current;
            return events != null && events.IsPointerOverGameObject();
        }

        // ---------------------------------------------------------------- incoming

        private void HandlePing(TeamPing ping)
        {
            ResolveSender(ping.Sender, out string name, out Color color);
            Color kindColor = PingColor(ping.Kind);
            PingMarker marker = NextMarker();
            marker.World = ping.Position;
            marker.StartedAt = Time.unscaledTime;
            marker.Color = kindColor;
            marker.Label.text = $"{name}: {PingLabel(ping.Kind)}";
            marker.Root.gameObject.SetActive(true);
            AddFeed(Loc.Get("comms.pinged", Colored(name, color), Colored(PingLabel(ping.Kind), kindColor)), Color.white);
        }

        private void HandleQuickChat(TeamQuickChat chat)
        {
            if (chat.MessageIndex < 0 || chat.MessageIndex >= MatchDirector.QuickMessages.Length)
                return;

            ResolveSender(chat.Sender, out string name, out Color color);
            string line = MatchDirector.QuickMessageText(chat.MessageIndex);
            AddFeed($"{Colored(name, color)}: {line}", Color.white);
            ShowBubble(chat.Sender, line);
        }

        private void HandleChat(TeamChat chat)
        {
            if (string.IsNullOrEmpty(chat.Text))
                return;

            ResolveSender(chat.Sender, out string name, out Color color);
            AddFeed($"{Colored(name, color)}: {chat.Text}", Color.white);
            ShowBubble(chat.Sender, chat.Text);
        }

        // ---------------------------------------------------------------- bubbles

        /// <summary>A bubble over the sender's character; a new line from the same player replaces the old one.</summary>
        private void ShowBubble(PlayerRef sender, string text)
        {
            PlayerProgression owner = FindCharacter(sender);
            if (owner == null)
                return;

            Bubble bubble = null;
            foreach (Bubble existing in _bubbles)
            {
                if (existing.Owner == owner || (bubble == null && !existing.Root.gameObject.activeSelf))
                    bubble = existing;
                if (existing.Owner == owner)
                    break;
            }

            if (bubble == null)
            {
                bubble = CreateBubble();
                _bubbles.Add(bubble);
            }

            bubble.Owner = owner;
            bubble.Anchor = FindHeadAnchor(owner);
            bubble.ShownAt = Time.unscaledTime;
            bubble.Text.text = text;
            // Short lines get a snug bubble, long ones wrap at BubbleMaxWidth.
            bubble.TextLayout.preferredWidth = Mathf.Min(bubble.Text.preferredWidth + 1f, BubbleMaxWidth);
            bubble.Root.gameObject.SetActive(true);
        }

        private void UpdateBubbles()
        {
            Camera view = Camera.main;
            Rect area = _bubbleLayer.rect;
            float now = Time.unscaledTime;
            foreach (Bubble bubble in _bubbles)
            {
                if (!bubble.Root.gameObject.activeSelf)
                    continue;

                float age = now - bubble.ShownAt;
                bool alive = bubble.Owner != null && bubble.Owner.Object != null && bubble.Owner.Object.IsValid;
                if (age >= BubbleSeconds || !alive || view == null)
                {
                    bubble.Root.gameObject.SetActive(false);
                    continue;
                }

                Vector3 world = bubble.Anchor != null ? bubble.Anchor.position : bubble.Owner.transform.position;
                world += Vector3.up * BubbleHeadGap;
                Vector3 viewport = view.WorldToViewportPoint(world);
                bool visible = viewport.z > 0f && viewport.x > -0.1f && viewport.x < 1.1f && viewport.y > -0.1f && viewport.y < 1.1f;
                bubble.Group.alpha = visible ? Mathf.Clamp01((BubbleSeconds - age) / 0.5f) * Mathf.Clamp01(age / 0.12f) : 0f;
                if (!visible)
                    continue;

                // Kept inside the safe area: a bubble near the edge slides in instead of being cut.
                Vector2 size = bubble.Root.rect.size;
                Vector2 local = new Vector2((viewport.x - 0.5f) * area.width, (viewport.y - 0.5f) * area.height);
                local.x = Mathf.Clamp(local.x, area.xMin + size.x * 0.5f + 8f, area.xMax - size.x * 0.5f - 8f);
                local.y = Mathf.Clamp(local.y, area.yMin + 8f, area.yMax - size.y - 8f);
                bubble.Root.anchoredPosition = local;
            }
        }

        private Bubble CreateBubble()
        {
            var root = new GameObject("Bubble", typeof(RectTransform), typeof(Image), typeof(CanvasGroup),
                typeof(VerticalLayoutGroup), typeof(ContentSizeFitter)).GetComponent<RectTransform>();
            root.SetParent(_bubbleLayer, false);
            root.pivot = new Vector2(0.5f, 0f);
            var image = root.GetComponent<Image>();
            image.sprite = UnityEngine.Resources.Load<Sprite>("atlas/UI_PromptBG");
            image.type = image.sprite != null && image.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.color = image.sprite != null ? new Color(1f, 1f, 1f, 0.95f) : new Color(0.08f, 0.07f, 0.1f, 0.88f);
            image.raycastTarget = false;
            var layout = root.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 10, 12);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var fitter = root.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            CanvasGroup group = root.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            Text text = CreateText(root, "Text", 24, FontStyle.Normal, TextAnchor.MiddleCenter, Color.white);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            LayoutElement element = text.gameObject.AddComponent<LayoutElement>();
            return new Bubble { Root = root, Group = group, Text = text, TextLayout = element };
        }

        private static PlayerProgression FindCharacter(PlayerRef sender)
        {
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player != null && player.Object != null && player.Object.IsValid && player.Object.InputAuthority == sender)
                    return player;
            }

            return null;
        }

        /// <summary>The head bar over the character (name, HP), so the bubble sits just above it.</summary>
        private static Transform FindHeadAnchor(PlayerProgression owner)
        {
            PlayerController controller = owner.Controller;
            PlayerHeadBarView headBar = controller != null ? controller.GetComponentInChildren<PlayerHeadBarView>(true) : null;
            return headBar != null ? headBar.transform : null;
        }

        /// <summary>Announces teammates who lose the connection or come back, from the replicated lobby slots.</summary>
        private void PollRoster()
        {
            LobbyManager lobby = FusionLauncher.Active != null ? FusionLauncher.Active.LobbyManager : null;
            if (lobby == null || lobby.Object == null || !lobby.Object.IsValid || !lobby.GameStarted)
            {
                _rosterPrimed = false;
                return;
            }

            for (int slot = 0; slot < LobbyManager.MaxPlayers; slot++)
            {
                bool occupied = lobby.TryGetPlayer(slot, out LobbyPlayerData data);
                bool disconnected = occupied && data.IsDisconnected;
                string name = occupied ? data.NickName.ToString() : _knownNames[slot];
                if (_rosterPrimed && occupied && _knownOccupied[slot] && disconnected != _knownDisconnected[slot])
                {
                    string who = Colored(name, SlotColors[slot % SlotColors.Length]);
                    AddFeed(Loc.Get(disconnected ? "comms.disconnected" : "comms.rejoined", who), SystemColor);
                }

                _knownOccupied[slot] = occupied;
                _knownDisconnected[slot] = disconnected;
                _knownNames[slot] = name;
            }

            _rosterPrimed = true;
        }

        private static void ResolveSender(PlayerRef sender, out string name, out Color color)
        {
            name = Loc.Get("comms.teammate");
            color = SystemColor;
            LobbyManager lobby = FusionLauncher.Active != null ? FusionLauncher.Active.LobbyManager : null;
            if (lobby == null || lobby.Object == null || !lobby.Object.IsValid)
                return;

            int slot = lobby.FindSlot(sender);
            if (!lobby.TryGetPlayer(slot, out LobbyPlayerData data))
                return;

            color = SlotColors[slot % SlotColors.Length];
            bool isLocal = lobby.Runner != null && lobby.Runner.LocalPlayer == sender;
            name = isLocal ? Loc.Get("common.you") : data.NickName.ToString();
        }

        // ---------------------------------------------------------------- feed

        private void AddFeed(string richText, Color color)
        {
            FeedLine line;
            if (_feed.Count < FeedLines)
            {
                line = CreateFeedLine();
            }
            else
            {
                line = _feed[0];
                _feed.RemoveAt(0);
            }

            line.Text.text = richText;
            line.Text.color = color;
            line.Group.alpha = 1f;
            line.ShownAt = Time.unscaledTime;
            line.Text.gameObject.SetActive(true);
            _feed.Add(line);
            LayoutFeed();
        }

        private FeedLine CreateFeedLine()
        {
            Text text = CreateText(_feedRoot, "Line", 26, FontStyle.Normal, TextAnchor.MiddleLeft, Color.white);
            text.rectTransform.anchorMin = new Vector2(0f, 1f);
            text.rectTransform.anchorMax = new Vector2(1f, 1f);
            text.rectTransform.pivot = new Vector2(0f, 1f);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            // Fades the whole line, colored names included (rich-text colors ignore the Text alpha).
            CanvasGroup group = text.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            return new FeedLine { Text = text, Group = group };
        }

        private void LayoutFeed()
        {
            for (int index = 0; index < _feed.Count; index++)
            {
                RectTransform rect = _feed[index].Text.rectTransform;
                rect.offsetMin = new Vector2(0f, -(index + 1) * 40f);
                rect.offsetMax = new Vector2(0f, -index * 40f);
            }
        }

        private void UpdateFeed()
        {
            float now = Time.unscaledTime;
            for (int index = _feed.Count - 1; index >= 0; index--)
            {
                FeedLine line = _feed[index];
                float age = now - line.ShownAt;
                if (age >= FeedSeconds)
                {
                    line.Text.gameObject.SetActive(false);
                    Destroy(line.Text.gameObject);
                    _feed.RemoveAt(index);
                    LayoutFeed();
                    continue;
                }

                line.Group.alpha = Mathf.Clamp01((FeedSeconds - age) / FeedFadeSeconds);
            }
        }

        // ---------------------------------------------------------------- pings

        private void UpdatePings()
        {
            Camera view = Camera.main;
            Vector2 size = _pingLayer.rect.size;
            float now = Time.unscaledTime;
            foreach (PingMarker marker in _pings)
            {
                if (!marker.Root.gameObject.activeSelf)
                    continue;

                float age = now - marker.StartedAt;
                if (age >= PingSeconds || view == null)
                {
                    marker.Root.gameObject.SetActive(false);
                    continue;
                }

                float alpha = Mathf.Clamp01((PingSeconds - age) / 0.6f);
                Vector3 viewport = view.WorldToViewportPoint(marker.World);
                bool onScreen = viewport.z > 0f && viewport.x > 0.04f && viewport.x < 0.96f && viewport.y > 0.04f && viewport.y < 0.96f;
                Vector2 direction = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f);
                Vector2 local;
                if (onScreen)
                {
                    local = new Vector2(direction.x * size.x, direction.y * size.y);
                }
                else
                {
                    if (direction.sqrMagnitude < 0.0001f)
                        direction = Vector2.up;
                    Vector2 half = size * 0.5f - new Vector2(EdgeMargin, EdgeMargin);
                    float stretch = Mathf.Min(half.x / Mathf.Max(0.0001f, Mathf.Abs(direction.x * size.x)),
                        half.y / Mathf.Max(0.0001f, Mathf.Abs(direction.y * size.y)));
                    local = new Vector2(direction.x * size.x, direction.y * size.y) * stretch;
                }

                marker.Root.anchoredPosition = local;
                float pulse = Mathf.Repeat(age * 1.6f, 1f);
                marker.Ring.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.4f, pulse);
                marker.Ring.color = WithAlpha(marker.Color, (1f - pulse) * alpha);
                marker.Dot.color = WithAlpha(marker.Color, alpha);
                marker.Dot.gameObject.SetActive(onScreen);
                marker.Arrow.gameObject.SetActive(!onScreen);
                if (!onScreen)
                {
                    float angle = Mathf.Atan2(direction.y * size.y, direction.x * size.x) * Mathf.Rad2Deg;
                    marker.Arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
                    marker.Arrow.color = WithAlpha(marker.Color, alpha);
                }

                marker.Label.color = WithAlpha(Color.white, alpha);
            }
        }

        private PingMarker NextMarker()
        {
            foreach (PingMarker marker in _pings)
            {
                if (!marker.Root.gameObject.activeSelf)
                    return marker;
            }

            var root = new GameObject("Ping", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(_pingLayer, false);
            root.sizeDelta = new Vector2(120f, 120f);

            var ring = new GameObject("Ring", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            ring.rectTransform.SetParent(root, false);
            ring.rectTransform.sizeDelta = new Vector2(120f, 120f);
            ring.sprite = UiFx.Ring;
            ring.raycastTarget = false;

            var dot = new GameObject("Dot", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            dot.rectTransform.SetParent(root, false);
            dot.rectTransform.sizeDelta = new Vector2(44f, 44f);
            dot.sprite = UiFx.Glow;
            dot.raycastTarget = false;

            var arrow = new GameObject("Arrow", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            arrow.rectTransform.SetParent(root, false);
            arrow.rectTransform.sizeDelta = new Vector2(56f, 56f);
            arrow.sprite = ThreatIndicators.ArrowSprite();
            arrow.raycastTarget = false;

            Text label = CreateText(root, "Label", 24, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            label.rectTransform.sizeDelta = new Vector2(360f, 36f);
            label.rectTransform.anchoredPosition = new Vector2(0f, 64f);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;

            var created = new PingMarker { Root = root, Ring = ring, Dot = dot, Arrow = arrow, Label = label };
            _pings.Add(created);
            return created;
        }

        // ---------------------------------------------------------------- helpers

        private static Sprite _chatIcon;

        /// <summary>
        /// A white speech bubble with a tail at the bottom left and three dots cut out, drawn once (anti-aliased
        /// from distance fields) so the button needs no extra art.
        /// </summary>
        private static Sprite ChatIconSprite()
        {
            if (_chatIcon != null)
                return _chatIcon;

            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            Vector2 bodyCenter = new Vector2(64f, 72f);
            Vector2 bodyHalf = new Vector2(52f, 38f);
            const float radius = 24f;
            Vector2 tailA = new Vector2(30f, 44f), tailB = new Vector2(56f, 44f), tailTip = new Vector2(20f, 12f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    // Rounded rectangle: signed distance, negative inside.
                    Vector2 q = new Vector2(Mathf.Abs(p.x - bodyCenter.x), Mathf.Abs(p.y - bodyCenter.y)) - bodyHalf + new Vector2(radius, radius);
                    float body = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
                    float tail = InsideTriangle(p, tailA, tailB, tailTip) ? -1f : 1f;
                    float alpha = Mathf.Max(Mathf.Clamp01(0.5f - body), tail < 0f ? 1f : 0f);

                    // Three dots cut out of the bubble.
                    for (int dot = 0; dot < 3; dot++)
                    {
                        float distance = Vector2.Distance(p, new Vector2(38f + dot * 26f, 72f)) - 8.5f;
                        alpha = Mathf.Min(alpha, Mathf.Clamp01(distance + 0.5f));
                    }

                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply();
            _chatIcon = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _chatIcon;
        }

        private static bool InsideTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool negative = d1 < 0f || d2 < 0f || d3 < 0f;
            bool positive = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(negative && positive);
        }

        public static string PingLabel(TeamPingKind kind)
        {
            switch (kind)
            {
                case TeamPingKind.Danger: return Loc.Get("comms.danger");
                case TeamPingKind.Help: return Loc.Get("comms.help");
                default: return Loc.Get("comms.come");
            }
        }

        public static Color PingColor(TeamPingKind kind)
        {
            switch (kind)
            {
                case TeamPingKind.Danger: return new Color(1f, 0.3f, 0.25f);
                case TeamPingKind.Help: return new Color(1f, 0.85f, 0.25f);
                default: return new Color(0.35f, 0.85f, 1f);
            }
        }

        private static string Colored(string text, Color color)
        {
            return $"<color=#{ColorUtility.ToHtmlStringRGB(color)}><b>{text}</b></color>";
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private Text CreateText(Transform parent, string name, int size, FontStyle style, TextAnchor alignment, Color color)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(parent, false);
            text.font = _font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = alignment;
            text.color = color;
            text.supportRichText = true;
            text.raycastTarget = false;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private sealed class Bubble
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public Text Text;
            public LayoutElement TextLayout;
            public PlayerProgression Owner;
            public Transform Anchor;
            public float ShownAt;
        }

        private sealed class FeedLine
        {
            public Text Text;
            public CanvasGroup Group;
            public float ShownAt;
        }

        private sealed class PingMarker
        {
            public RectTransform Root;
            public Image Ring;
            public Image Dot;
            public Image Arrow;
            public Text Label;
            public Vector2 World;
            public float StartedAt;
            public Color Color;
        }
    }
}
