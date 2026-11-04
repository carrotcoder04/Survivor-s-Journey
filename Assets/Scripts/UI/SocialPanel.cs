using System;
using System.Collections.Generic;
using Data.Models;
using Network;
using Network.Messages;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Home's social panel with two tabs: the leaderboard (whole server or friends only, by level then exp) and friends
    /// (search by name, requests received / sent, friends with online state and "join their room"). Everything comes from
    /// SurvivalsJourneyServer through <see cref="NetworkManager"/>; the panel only shows it. Built at runtime on the Home
    /// canvas (no scene editing), styled with the clone atlas like the other Home panels.
    /// </summary>
    public sealed class SocialPanel : MonoBehaviour
    {
        public enum Tab
        {
            Leaderboard,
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
        private static readonly Color[] PodiumColors =
        {
            new Color(1f, 0.82f, 0.25f), new Color(0.82f, 0.86f, 0.92f), new Color(0.85f, 0.55f, 0.3f)
        };

        private NetworkManager _network;
        private Font _font;
        private RectTransform _panel;
        private RectTransform _content;
        private Text _statusText;
        private Text _footerText;
        private InputField _searchInput;
        private GameObject _searchRow;
        private GameObject _boardFilterRow;
        private Button _leaderboardTab;
        private Button _friendsTab;
        private Button _allButton;
        private Button _friendsOnlyButton;
        private Tab _tab;
        private bool _friendsOnly;
        private FriendListResult _friends = new FriendListResult();
        private FriendInfo[] _searchResults = Array.Empty<FriendInfo>();
        private LeaderboardResult _board;
        private readonly List<GameObject> _rows = new List<GameObject>();
        private readonly HashSet<int> _invited = new HashSet<int>();
        private GameObject _tabsRow;

        public event Action Closed;

        /// <summary>A friend in a waiting room: Home opens the lobby and joins with this code.</summary>
        public event Action<string> JoinRoomRequested;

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
            _network.OnLeaderboard -= HandleLeaderboard;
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
            _network.OnLeaderboard += HandleLeaderboard;
            _network.OnInviteResult += HandleInviteResult;
        }

        private void ShowTab(Tab tab)
        {
            _tab = tab;
            _tabsRow.SetActive(tab != Tab.Invite);
            SetTabLook(_leaderboardTab, tab == Tab.Leaderboard);
            SetTabLook(_friendsTab, tab == Tab.Friends);
            _boardFilterRow.SetActive(tab == Tab.Leaderboard);
            _searchRow.SetActive(tab == Tab.Friends);
            if (tab == Tab.Leaderboard)
            {
                SetFilter(_friendsOnly);
            }
            else
            {
                _searchResults = Array.Empty<FriendInfo>();
                if (tab == Tab.Invite)
                    _invited.Clear();
                RefreshFriends();
            }

            Render();
        }

        private void SetFilter(bool friendsOnly)
        {
            _friendsOnly = friendsOnly;
            SetTabLook(_allButton, !friendsOnly);
            SetTabLook(_friendsOnlyButton, friendsOnly);
            _board = null;
            Render();
            if (_network == null || !_network.GetLeaderboard(friendsOnly))
                SetStatus("Chưa kết nối tới server.");
        }

        private void Search()
        {
            string name = _searchInput.text?.Trim() ?? string.Empty;
            if (name.Length < 2)
            {
                SetStatus("Nhập ít nhất 2 ký tự để tìm.");
                return;
            }

            SetStatus("Đang tìm...");
            _network?.SearchCharacters(name);
        }

        private void HandleFriendList(FriendListResult result)
        {
            _friends = result ?? new FriendListResult();
            IncomingCountChanged?.Invoke(IncomingCount);
            if (gameObject.activeSelf && _tab != Tab.Leaderboard)
                Render();
        }

        private void HandleSearch(SearchCharactersResult result)
        {
            _searchResults = result?.Results ?? Array.Empty<FriendInfo>();
            SetStatus(_searchResults.Length == 0 ? "Không tìm thấy nhân vật nào." : string.Empty);
            if (_tab == Tab.Friends)
                Render();
        }

        private void HandleFriendAction(MessageTag tag, FriendActionResult result)
        {
            if (!result.Success)
            {
                SetStatus(result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : "Thao tác thất bại.");
                return;
            }

            switch (tag)
            {
                case MessageTag.SendFriendRequest: SetStatus("Đã gửi lời mời kết bạn."); break;
                case MessageTag.AcceptFriend: SetStatus("Đã trở thành bạn bè."); break;
                case MessageTag.DeclineFriend: SetStatus("Đã bỏ lời mời."); break;
                case MessageTag.RemoveFriend: SetStatus("Đã hủy kết bạn."); break;
            }
        }

        private void HandleInviteResult(FriendActionResult result)
        {
            if (_tab != Tab.Invite)
                return;

            SetStatus(result.Success
                ? "Đã gửi lời mời vào phòng."
                : result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : "Không mời được.");
        }

        private void HandleLeaderboard(LeaderboardResult result)
        {
            if (result == null || result.FriendsOnly != _friendsOnly)
                return;

            _board = result;
            if (_tab == Tab.Leaderboard)
                Render();
        }

        // ------------------------------------------------------------------ rendering

        private void Render()
        {
            foreach (GameObject row in _rows)
                Destroy(row);
            _rows.Clear();

            if (_tab == Tab.Leaderboard)
                RenderLeaderboard();
            else if (_tab == Tab.Invite)
                RenderInvite();
            else
                RenderFriends();
        }

        private void RenderLeaderboard()
        {
            if (_board == null)
            {
                AddNote("Đang tải bảng xếp hạng...");
                _footerText.text = string.Empty;
                return;
            }

            if (_board.Entries == null || _board.Entries.Length == 0)
                AddNote(_friendsOnly ? "Chưa có bạn bè nào để xếp hạng." : "Chưa có ai trên bảng xếp hạng.");

            int me = _board.Me != null ? _board.Me.CharacterId : 0;
            foreach (LeaderboardEntry entry in _board.Entries ?? Array.Empty<LeaderboardEntry>())
            {
                RectTransform row = AddRow(entry.CharacterId == me);
                Color rankColor = entry.Rank >= 1 && entry.Rank <= PodiumColors.Length ? PodiumColors[entry.Rank - 1] : TextColor;
                AddCell(row, $"#{entry.Rank}", 90, entry.Rank <= 3 ? 30 : 26, rankColor, TextAnchor.MiddleCenter);
                AddCell(row, entry.Name, 0, 26, TextColor, TextAnchor.MiddleLeft, flexible: true);
                AddCell(row, CharacterClassText.Get(entry.Class), 200, 24, QuietColor, TextAnchor.MiddleLeft);
                AddCell(row, $"Cấp {entry.Level}", 140, 26, TextColor, TextAnchor.MiddleLeft);
                AddCell(row, $"{entry.Exp:N0} exp", 170, 22, QuietColor, TextAnchor.MiddleRight);
            }

            _footerText.text = _board.Me != null && _board.Me.Rank > 0
                ? $"Hạng của bạn: #{_board.Me.Rank}  ·  Cấp {_board.Me.Level}  ·  {_board.Me.Exp:N0} exp"
                : string.Empty;
        }

        private void RenderFriends()
        {
            _footerText.text = $"Bạn bè: {_friends.Friends?.Length ?? 0}";
            var known = new HashSet<int>();

            if (_searchResults.Length > 0)
            {
                AddHeader("Kết quả tìm kiếm");
                foreach (FriendInfo info in _friends.Friends ?? Array.Empty<FriendInfo>()) known.Add(info.CharacterId);
                foreach (FriendInfo info in _friends.Outgoing ?? Array.Empty<FriendInfo>()) known.Add(info.CharacterId);
                foreach (FriendInfo info in _searchResults)
                {
                    RectTransform row = PersonRow(info, false);
                    bool already = known.Contains(info.CharacterId);
                    int id = info.CharacterId;
                    AddButton(row, already ? "Đã thêm" : "Kết bạn", 170, () => Act(_network.SendFriendRequest(id)), !already);
                }
            }

            FriendInfo[] incoming = _friends.Incoming ?? Array.Empty<FriendInfo>();
            if (incoming.Length > 0)
            {
                AddHeader($"Lời mời kết bạn ({incoming.Length})");
                foreach (FriendInfo info in incoming)
                {
                    RectTransform row = PersonRow(info, false);
                    int id = info.CharacterId;
                    AddButton(row, "Đồng ý", 150, () => Act(_network.AcceptFriend(id)));
                    AddButton(row, "Từ chối", 150, () => Act(_network.DeclineFriend(id)));
                }
            }

            FriendInfo[] friends = _friends.Friends ?? Array.Empty<FriendInfo>();
            AddHeader($"Bạn bè ({friends.Length})");
            if (friends.Length == 0)
                AddNote("Chưa có bạn bè. Tìm theo tên ở ô bên trên để kết bạn.");
            foreach (FriendInfo info in friends)
            {
                RectTransform row = PersonRow(info, true);
                int id = info.CharacterId;
                string code = info.RoomCode;
                if (!string.IsNullOrEmpty(code))
                    AddButton(row, "Vào phòng", 170, () => JoinRoomRequested?.Invoke(code));
                AddButton(row, "Hủy bạn", 150, () => Act(_network.RemoveFriend(id)));
            }

            FriendInfo[] outgoing = _friends.Outgoing ?? Array.Empty<FriendInfo>();
            if (outgoing.Length > 0)
            {
                AddHeader($"Đã gửi lời mời ({outgoing.Length})");
                foreach (FriendInfo info in outgoing)
                {
                    RectTransform row = PersonRow(info, false);
                    int id = info.CharacterId;
                    AddButton(row, "Hủy lời mời", 190, () => Act(_network.DeclineFriend(id)));
                }
            }
        }

        private void RenderInvite()
        {
            _footerText.text = "Mời bạn đang online vào phòng chờ của bạn";
            AddHeader("Bạn bè đang online");
            int shown = 0;
            foreach (FriendInfo info in _friends.Friends ?? Array.Empty<FriendInfo>())
            {
                if (!info.Online)
                    continue;

                shown++;
                RectTransform row = PersonRow(info, true);
                int id = info.CharacterId;
                bool invited = _invited.Contains(id);
                AddButton(row, invited ? "Đã mời" : "Mời", 150, () =>
                {
                    if (_network != null && _network.InviteToRoom(id))
                    {
                        _invited.Add(id);
                        SetStatus("Đang gửi lời mời...");
                        Render();
                    }
                    else
                    {
                        SetStatus("Chưa kết nối tới server.");
                    }
                }, !invited);
            }

            if (shown == 0)
                AddNote("Không có bạn nào đang online.");
        }

        private RectTransform PersonRow(FriendInfo info, bool showOnline)
        {
            RectTransform row = AddRow(false);
            if (showOnline)
                AddCell(row, "●", 40, 26, info.Online ? OnlineColor : new Color(0.5f, 0.5f, 0.5f), TextAnchor.MiddleCenter);
            AddCell(row, info.Name, 0, 26, TextColor, TextAnchor.MiddleLeft, flexible: true);
            AddCell(row, CharacterClassText.Get(info.Class), 190, 24, QuietColor, TextAnchor.MiddleLeft);
            AddCell(row, $"Cấp {info.Level}", 110, 24, TextColor, TextAnchor.MiddleLeft);
            if (showOnline)
                AddCell(row, info.Online ? (string.IsNullOrEmpty(info.RoomCode) ? "Online" : "Đang chờ trận") : "Offline", 160, 22,
                    info.Online ? OnlineColor : QuietColor, TextAnchor.MiddleLeft);
            return row;
        }

        private void Act(bool sent)
        {
            SetStatus(sent ? "Đang xử lý..." : "Chưa kết nối tới server.");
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

            // Tabs and close button under the frame's rope (top padding of the wood frame).
            RectTransform tabs = Strip(_panel, "Tabs", -110f, 76f, 24f);
            _tabsRow = tabs.gameObject;
            _leaderboardTab = AddButton(tabs, "Xếp hạng", 260, () => ShowTab(Tab.Leaderboard));
            _friendsTab = AddButton(tabs, "Bạn bè", 260, () => ShowTab(Tab.Friends));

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

            // Leaderboard filter / friend search, on the same line under the tabs.
            RectTransform filter = Strip(_panel, "BoardFilter", -196f, 64f, 16f);
            _boardFilterRow = filter.gameObject;
            _allButton = AddButton(filter, "Toàn server", 220, () => SetFilter(false));
            _friendsOnlyButton = AddButton(filter, "Bạn bè", 220, () => SetFilter(true));

            RectTransform search = Strip(_panel, "Search", -196f, 64f, 16f);
            _searchRow = search.gameObject;
            _searchInput = AddInput(search, "Nhập tên nhân vật...", 620);
            AddButton(search, "Tìm", 160, Search);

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

        private static void SetTabLook(Button button, bool selected)
        {
            if (button == null)
                return;

            var image = button.GetComponent<Image>();
            image.color = selected ? Color.white : new Color(0.55f, 0.55f, 0.55f);
            button.transform.localScale = Vector3.one;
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
