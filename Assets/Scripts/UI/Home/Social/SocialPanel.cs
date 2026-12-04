using System;
using System.Collections.Generic;
using Data.Models;
using Network;
using Network.Messages;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// Home's friends panel: search by name, requests received / sent, friends with online state and "join their room";
    /// opened from the waiting room it lists online friends to invite. The leaderboard has its own panel
    /// (<see cref="LeaderboardPanel"/>). Everything comes from
    /// SurvivalsJourneyServer through <see cref="NetworkManager"/>; the panel only shows it. Built at runtime on the Home
    /// canvas (no scene editing), styled with the clone atlas like the other Home panels.
    /// </summary>
    public sealed class SocialPanel : MonoBehaviour
    {
        public enum Tab
        {
            Friends,

            /// <summary>From the waiting room: online friends with an "invite" button.</summary>
            Invite
        }

        private const string PanelSpritePath = "texture/largeui/UI_TXNewComer_BG";
        private const string ButtonSpritePath = "atlas/btn_retreat_270x89";
        private const string InsetSpritePath = "atlas/UI_PromptBG";
        private const string InputSpritePath = "atlas/UI_PromptBG_0";
        private const string CloseSpritePath = "atlas/btn_menuClose_46x46";
        private const float RowHeight = 64f;

        private static readonly Color TextColor = new Color(1f, 0.94f, 0.82f);
        private static readonly Color QuietColor = new Color(1f, 0.94f, 0.82f, 0.6f);
        private static readonly Color OnlineColor = new Color(0.45f, 1f, 0.5f);

        private NetworkManager _network;
        private Font _font;
        private RectTransform _panel;
        private RectTransform _content;
        private Text _statusText;
        private Text _footerText;
        private InputField _searchInput;
        private GameObject _searchRow;
        private Text _titleText;
        private Tab _tab;
        private FriendListResult _friends = new FriendListResult();
        private FriendInfo[] _searchResults = Array.Empty<FriendInfo>();
        private readonly List<GameObject> _rows = new List<GameObject>();
        private readonly HashSet<int> _invited = new HashSet<int>();

        public event Action Closed;

        /// <summary>A friend in a waiting room: Home opens the lobby and joins with this code.</summary>
        public event Action<string> JoinRoomRequested;

        /// <summary>"Nhắn" on an online friend: Home opens the chat on a private conversation with them.</summary>
        public event Action<int, string> PrivateChatRequested;

        /// <summary>Requests received changed (badge on the Home button).</summary>
        public event Action<int> IncomingCountChanged;

        public int IncomingCount => _friends.Incoming?.Length ?? 0;

        public static SocialPanel Create(RectTransform canvasRoot, Font font, NetworkManager network)
        {
            var root = new GameObject("SocialPanel", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(canvasRoot, false);
            Stretch(root);
            var panel = root.gameObject.AddComponent<SocialPanel>();
            panel._network = network;
            panel._font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            panel.Build(root);
            panel.Subscribe();
            root.gameObject.SetActive(false);
            return panel;
        }

        public void Open(Tab tab)
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            SetStatus(string.Empty);
            ShowTab(tab);
        }

        public void Close()
        {
            gameObject.SetActive(false);
            // The invite list opens over the waiting room: closing it goes back there, not to the map.
            if (_tab != Tab.Invite)
                Closed?.Invoke();
        }

        /// <summary>Asks for the friend list in the background (badge), even while the panel is closed.</summary>
        public void RefreshFriends() => _network?.GetFriends();

        private void OnDestroy()
        {
            if (_network == null)
                return;

            _network.OnFriendList -= HandleFriendList;
            _network.OnCharacterSearch -= HandleSearch;
            _network.OnFriendAction -= HandleFriendAction;
            _network.OnFriendUpdate -= RefreshFriends;
            _network.OnInviteResult -= HandleInviteResult;
        }

        private void Subscribe()
        {
            if (_network == null)
                return;

            _network.OnFriendList += HandleFriendList;
            _network.OnCharacterSearch += HandleSearch;
            _network.OnFriendAction += HandleFriendAction;
            _network.OnFriendUpdate += RefreshFriends;
            _network.OnInviteResult += HandleInviteResult;
        }

        private void ShowTab(Tab tab)
        {
            _tab = tab;
            _titleText.text = Loc.Get(tab == Tab.Invite ? "social.title_invite" : "social.title");
            _searchRow.SetActive(tab == Tab.Friends);
            _searchResults = Array.Empty<FriendInfo>();
            if (tab == Tab.Invite)
                _invited.Clear();
            RefreshFriends();
            Render();
        }

        private void Search()
        {
            string name = _searchInput.text?.Trim() ?? string.Empty;
            if (name.Length < 2)
            {
                SetStatus(Loc.Get("social.min_chars"));
                return;
            }

            SetStatus(Loc.Get("social.searching"));
            _network?.SearchCharacters(name);
        }

        private void HandleFriendList(FriendListResult result)
        {
            _friends = result ?? new FriendListResult();
            IncomingCountChanged?.Invoke(IncomingCount);
            if (gameObject.activeSelf)
                Render();
        }

        private void HandleSearch(SearchCharactersResult result)
        {
            _searchResults = result?.Results ?? Array.Empty<FriendInfo>();
            SetStatus(_searchResults.Length == 0 ? Loc.Get("social.no_results") : string.Empty);
            if (_tab == Tab.Friends)
                Render();
        }

        private void HandleFriendAction(MessageTag tag, FriendActionResult result)
        {
            if (!result.Success)
            {
                SetStatus(result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : Loc.Get("common.action_failed"));
                return;
            }

            switch (tag)
            {
                case MessageTag.SendFriendRequest: SetStatus(Loc.Get("social.request_sent")); break;
                case MessageTag.AcceptFriend: SetStatus(Loc.Get("social.now_friends")); break;
                case MessageTag.DeclineFriend: SetStatus(Loc.Get("social.request_removed")); break;
                case MessageTag.RemoveFriend: SetStatus(Loc.Get("social.unfriended")); break;
            }
        }

        private void HandleInviteResult(FriendActionResult result)
        {
            if (_tab != Tab.Invite)
                return;

            SetStatus(result.Success
                ? Loc.Get("social.invite_sent")
                : result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : Loc.Get("social.invite_failed"));
        }

        // ------------------------------------------------------------------ rendering

        private void Render()
        {
            foreach (GameObject row in _rows)
                Destroy(row);
            _rows.Clear();

            if (_tab == Tab.Invite)
                RenderInvite();
            else
                RenderFriends();
        }

        private void RenderFriends()
        {
            _footerText.text = Loc.Get("social.friend_count", _friends.Friends?.Length ?? 0);
            var known = new HashSet<int>();

            if (_searchResults.Length > 0)
            {
                AddHeader(Loc.Get("social.search_results"));
                foreach (FriendInfo info in _friends.Friends ?? Array.Empty<FriendInfo>()) known.Add(info.CharacterId);
                foreach (FriendInfo info in _friends.Outgoing ?? Array.Empty<FriendInfo>()) known.Add(info.CharacterId);
                foreach (FriendInfo info in _searchResults)
                {
                    RectTransform row = PersonRow(info, false);
                    bool already = known.Contains(info.CharacterId);
                    int id = info.CharacterId;
                    AddButton(row, Loc.Get(already ? "social.added" : "social.add"), 170, () => Act(_network.SendFriendRequest(id)), !already);
                }
            }

            FriendInfo[] incoming = _friends.Incoming ?? Array.Empty<FriendInfo>();
            if (incoming.Length > 0)
            {
                AddHeader(Loc.Get("social.incoming", incoming.Length));
                foreach (FriendInfo info in incoming)
                {
                    RectTransform row = PersonRow(info, false);
                    int id = info.CharacterId;
                    AddButton(row, Loc.Get("social.accept"), 150, () => Act(_network.AcceptFriend(id)));
                    AddButton(row, Loc.Get("social.decline"), 150, () => Act(_network.DeclineFriend(id)));
                }
            }

            FriendInfo[] friends = _friends.Friends ?? Array.Empty<FriendInfo>();
            AddHeader(Loc.Get("social.friends_header", friends.Length));
            if (friends.Length == 0)
                AddNote(Loc.Get("social.no_friends"));
            foreach (FriendInfo info in friends)
            {
                RectTransform row = PersonRow(info, true);
                int id = info.CharacterId;
                string code = info.RoomCode;
                string name = info.Name;
                if (!string.IsNullOrEmpty(code))
                    AddButton(row, Loc.Get("lobby.join"), 170, () => JoinRoomRequested?.Invoke(code));
                if (info.Online)
                    AddButton(row, Loc.Get("social.message"), 130, () => PrivateChatRequested?.Invoke(id, name));
                AddButton(row, Loc.Get("social.remove"), 150, () => Act(_network.RemoveFriend(id)));
            }

            FriendInfo[] outgoing = _friends.Outgoing ?? Array.Empty<FriendInfo>();
            if (outgoing.Length > 0)
            {
                AddHeader(Loc.Get("social.outgoing", outgoing.Length));
                foreach (FriendInfo info in outgoing)
                {
                    RectTransform row = PersonRow(info, false);
                    int id = info.CharacterId;
                    AddButton(row, Loc.Get("social.cancel_request"), 190, () => Act(_network.DeclineFriend(id)));
                }
            }
        }

        private void RenderInvite()
        {
            _footerText.text = Loc.Get("social.invite_footer");
            AddHeader(Loc.Get("social.online_friends"));
            int shown = 0;
            foreach (FriendInfo info in _friends.Friends ?? Array.Empty<FriendInfo>())
            {
                if (!info.Online)
                    continue;

                shown++;
                RectTransform row = PersonRow(info, true);
                int id = info.CharacterId;
                bool invited = _invited.Contains(id);
                AddButton(row, Loc.Get(invited ? "social.invited" : "social.invite"), 150, () =>
                {
                    if (_network != null && _network.InviteToRoom(id))
                    {
                        _invited.Add(id);
                        SetStatus(Loc.Get("social.sending_invite"));
                        Render();
                    }
                    else
                    {
                        SetStatus(Loc.Get("common.not_connected"));
                    }
                }, !invited);
            }

            if (shown == 0)
                AddNote(Loc.Get("social.no_online"));
        }

        private RectTransform PersonRow(FriendInfo info, bool showOnline)
        {
            RectTransform row = AddRow(false);
            if (showOnline)
                AddCell(row, "●", 40, 26, info.Online ? OnlineColor : new Color(0.5f, 0.5f, 0.5f), TextAnchor.MiddleCenter);
            AddCell(row, info.Name, 0, 26, TextColor, TextAnchor.MiddleLeft, flexible: true);
            AddCell(row, CharacterClassText.Get(info.Class), 190, 24, QuietColor, TextAnchor.MiddleLeft);
            AddCell(row, Loc.Get("common.level", info.Level), 110, 24, TextColor, TextAnchor.MiddleLeft);
            if (showOnline)
                AddCell(row, info.Online ? (string.IsNullOrEmpty(info.RoomCode) ? "Online" : Loc.Get("social.in_room")) : "Offline", 160, 22,
                    info.Online ? OnlineColor : QuietColor, TextAnchor.MiddleLeft);
            return row;
        }

        private void Act(bool sent)
        {
            SetStatus(Loc.Get(sent ? "common.processing" : "common.not_connected"));
        }

        private void SetStatus(string message)
        {
            if (_statusText != null)
                _statusText.text = message ?? string.Empty;
        }

        // ------------------------------------------------------------------ building

        private void Build(RectTransform root)
        {
            var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            dim.rectTransform.SetParent(root, false);
            Stretch(dim.rectTransform);
            dim.color = new Color(0f, 0f, 0f, 0.65f);

            RectTransform safe = SafeArea.CreateContainer(root);
            _panel = new GameObject("Panel", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            _panel.SetParent(safe, false);
            _panel.anchorMin = new Vector2(0.5f, 0.5f);
            _panel.anchorMax = new Vector2(0.5f, 0.5f);
            _panel.sizeDelta = new Vector2(1500f, 920f);
            var frame = _panel.GetComponent<Image>();
            frame.sprite = UnityEngine.Resources.Load<Sprite>(PanelSpritePath);
            frame.type = frame.sprite != null && frame.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            frame.pixelsPerUnitMultiplier = 0.5f;
            frame.color = frame.sprite != null ? Color.white : new Color(0.25f, 0.18f, 0.12f, 0.98f);
            PanelPopIn.Attach(_panel.gameObject);

            // Title and close button under the frame's rope (top padding of the wood frame).
            _titleText = CreateText(_panel, "Title", 40, new Color(1f, 0.85f, 0.4f), TextAnchor.MiddleCenter);
            _titleText.fontStyle = FontStyle.Bold;
            Place(_titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(160f, -150f), new Vector2(-160f, -70f));

            var close = new GameObject("Close", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            close.SetParent(_panel, false);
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

            // Friend search under the title.
            RectTransform search = Strip(_panel, "Search", -196f, 64f, 16f);
            _searchRow = search.gameObject;
            _searchInput = AddInput(search, Loc.Get("social.search_placeholder"), 620);
            AddButton(search, Loc.Get("social.search"), 160, Search);

            // List.
            var scrollObject = new GameObject("List", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            var scrollRect = scrollObject.GetComponent<RectTransform>();
            scrollRect.SetParent(_panel, false);
            scrollRect.anchorMin = new Vector2(0f, 0f);
            scrollRect.anchorMax = new Vector2(1f, 1f);
            scrollRect.offsetMin = new Vector2(70f, 120f);
            scrollRect.offsetMax = new Vector2(-70f, -246f);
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
            layout.spacing = 6f;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            _content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollObject.GetComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = _content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            // Footer: own rank / friend count on the left, status on the right.
            _footerText = CreateText(_panel, "Footer", 26, TextColor, TextAnchor.MiddleLeft);
            Place(_footerText.rectTransform, new Vector2(0f, 0f), new Vector2(0.55f, 0f), new Vector2(80f, 60f), new Vector2(0f, 110f));
            _statusText = CreateText(_panel, "Status", 24, QuietColor, TextAnchor.MiddleRight);
            Place(_statusText.rectTransform, new Vector2(0.45f, 0f), new Vector2(1f, 0f), new Vector2(0f, 60f), new Vector2(-80f, 110f));
        }

        /// <summary>A centred row of buttons at <paramref name="y"/> from the panel top.</summary>
        private static RectTransform Strip(RectTransform panel, string name, float y, float height, float spacing)
        {
            var strip = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            strip.SetParent(panel, false);
            strip.anchorMin = new Vector2(0f, 1f);
            strip.anchorMax = new Vector2(1f, 1f);
            strip.pivot = new Vector2(0.5f, 0.5f);
            strip.sizeDelta = new Vector2(-260f, height);
            strip.anchoredPosition = new Vector2(0f, y);
            var layout = strip.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            return strip;
        }

        private RectTransform AddRow(bool highlight)
        {
            var row = new GameObject("Row", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement))
                .GetComponent<RectTransform>();
            row.SetParent(_content, false);
            row.GetComponent<LayoutElement>().preferredHeight = RowHeight;
            row.GetComponent<Image>().color = highlight ? new Color(1f, 0.8f, 0.3f, 0.22f) : new Color(0f, 0f, 0f, 0.22f);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 12f;
            layout.padding = new RectOffset(16, 12, 6, 6);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            _rows.Add(row.gameObject);
            return row;
        }

        private void AddHeader(string text)
        {
            Text label = CreateText(_content, "Header", 28, new Color(1f, 0.82f, 0.4f), TextAnchor.LowerLeft);
            label.text = text;
            label.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;
            _rows.Add(label.gameObject);
        }

        private void AddNote(string text)
        {
            Text label = CreateText(_content, "Note", 24, QuietColor, TextAnchor.MiddleCenter);
            label.text = text;
            label.gameObject.AddComponent<LayoutElement>().preferredHeight = 90f;
            _rows.Add(label.gameObject);
        }

        private void AddCell(RectTransform row, string text, float width, int size, Color color, TextAnchor alignment,
            bool flexible = false)
        {
            Text cell = CreateText(row, "Cell", size, color, alignment);
            cell.text = text ?? string.Empty;
            cell.horizontalOverflow = HorizontalWrapMode.Wrap;
            var element = cell.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.minWidth = flexible ? 120f : width;
            element.flexibleWidth = flexible ? 1f : 0f;
        }

        private Button AddButton(RectTransform parent, string label, float width, Action clicked, bool interactable = true)
        {
            var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var element = go.GetComponent<LayoutElement>();
            element.preferredWidth = width;
            element.minWidth = width;
            var image = go.GetComponent<Image>();
            image.sprite = UnityEngine.Resources.Load<Sprite>(ButtonSpritePath);
            image.type = image.sprite != null && image.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.color = image.sprite != null ? Color.white : new Color(0.55f, 0.35f, 0.15f);
            var button = go.GetComponent<Button>();
            button.interactable = interactable;
            button.onClick.AddListener(() => clicked?.Invoke());
            ButtonFeedback.Attach(button);
            Text text = CreateText(go.transform, "Label", 24, TextColor, TextAnchor.MiddleCenter);
            Stretch(text.rectTransform);
            text.text = label;
            return button;
        }

        private InputField AddInput(RectTransform parent, string placeholder, float width)
        {
            var go = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(InputField), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredWidth = width;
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
            hint.text = placeholder;
            hint.fontStyle = FontStyle.Italic;

            var input = go.GetComponent<InputField>();
            input.textComponent = text;
            input.placeholder = hint;
            input.characterLimit = 20;
            return input;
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
