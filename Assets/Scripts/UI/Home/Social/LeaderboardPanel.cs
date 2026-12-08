using System;
using System.Collections.Generic;
using Network;
using Network.Messages;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// Home's leaderboard (by level, then exp), whole server or friends only. The top three are portrait cards across the
    /// top (second, first, third) with a rank medal; everyone else is a full-width row with a rank, head icon, class,
    /// level and a bar of exp toward the next level; the player's own rank is pinned at the bottom.
    /// Data comes from SurvivalsJourneyServer (<see cref="NetworkManager.GetLeaderboard"/>). Built at runtime on the
    /// Home canvas, styled with the clone atlas like the other Home panels.
    /// </summary>
    public sealed class LeaderboardPanel : MonoBehaviour
    {
        private const string PanelSpritePath = "texture/largeui/UI_TXNewComer_BG";
        private const string ButtonSpritePath = "atlas/btn_retreat_270x89";
        private const string InsetSpritePath = "atlas/UI_PromptBG";
        private const string CloseSpritePath = "atlas/btn_menuClose_46x46";
        // UI_Rank_N1..N3: gold, silver, bronze medals.
        private const string MedalSpritePath = "atlas/UI_Rank_N";
        private const string CrownSpritePath = "atlas/UI_MPTopCrown";
        // Same rule as the backend (MatchOptions.ExpPerLevelStep): level N needs N x 100 exp for the next one.
        private const int ExpPerLevelStep = 100;
        private const float RowHeight = 60f;
        private const float CardWidth = 400f;
        private const float PortraitWidth = 300f;
        // Panel layout (1560 x 960), measured from its top and bottom edges.
        private const float CardsTop = 275f;
        private const float ListTop = 575f;
        private const float ListBottom = 160f;
        private const float MineBottom = 80f;
        private const float MineHeight = 65f;
        // Inset from the frame's sides so the bottom bar stays clear of its corner pegs.
        private const float SideInset = 130f;

        private static readonly Color TextColor = new Color(1f, 0.94f, 0.82f);
        private static readonly Color QuietColor = new Color(1f, 0.94f, 0.82f, 0.6f);
        private static readonly Color Gold = new Color(1f, 0.8f, 0.25f);
        private static readonly Color Silver = new Color(0.8f, 0.86f, 0.95f);
        private static readonly Color Bronze = new Color(0.9f, 0.55f, 0.3f);

        private NetworkManager _network;
        private Font _font;
        private bool _friendsOnly;
        private LeaderboardResult _board;
        private Button _allButton;
        private Button _friendsButton;
        private RectTransform _list;
        private Text _listNote;
        private Text _myRank;
        private Text _myDetail;
        private Image _myBar;
        private Image _myHead;
        private readonly Podium[] _podium = new Podium[3];
        private readonly List<GameObject> _rows = new List<GameObject>();
        private float _shownAt;

        public event Action Closed;

        public static LeaderboardPanel Create(RectTransform canvasRoot, Font font, NetworkManager network)
        {
            var root = new GameObject("LeaderboardPanel", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(canvasRoot, false);
            Stretch(root);
            var panel = root.gameObject.AddComponent<LeaderboardPanel>();
            panel._network = network;
            panel._font = font != null ? font : UnityEngine.Resources.Load<Font>("Fonts/Bitter-Medium");
            panel.Build(root);
            if (network != null)
                network.OnLeaderboard += panel.HandleLeaderboard;
            root.gameObject.SetActive(false);
            return panel;
        }

        public void Open()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            SetFilter(_friendsOnly);
        }

        public void Close()
        {
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        private void OnDestroy()
        {
            if (_network != null)
                _network.OnLeaderboard -= HandleLeaderboard;
        }

        private void SetFilter(bool friendsOnly)
        {
            _friendsOnly = friendsOnly;
            SetToggle(_allButton, !friendsOnly);
            SetToggle(_friendsButton, friendsOnly);
            _board = null;
            Render();
            if (_network == null || !_network.GetLeaderboard(friendsOnly))
                _listNote.text = Loc.Get("common.not_connected");
        }

        private void HandleLeaderboard(LeaderboardResult result)
        {
            if (result == null || result.FriendsOnly != _friendsOnly)
                return;

            _board = result;
            if (gameObject.activeSelf)
                Render();
        }

        private void Update()
        {
            // Second and third cards breathe a soft light; cards pop in one after another.
            float time = Time.unscaledTime;
            for (int index = 0; index < _podium.Length; index++)
            {
                Podium spot = _podium[index];
                if (spot == null || !spot.Root.gameObject.activeSelf)
                    continue;

                if (spot.Glow != null)
                {
                    Color glow = spot.Glow.color;
                    glow.a = 0.45f + 0.15f * Mathf.Sin(time * 2.2f + index);
                    spot.Glow.color = glow;
                }

                float pop = Mathf.Clamp01((time - _shownAt - index * 0.12f) / 0.35f);
                spot.Root.localScale = Vector3.one * (pop < 1f ? EaseOutBack(pop) : 1f);
            }
        }

        // ------------------------------------------------------------------ rendering

        private void Render()
        {
            foreach (GameObject row in _rows)
                Destroy(row);
            _rows.Clear();
            _shownAt = Time.unscaledTime;

            LeaderboardEntry[] entries = _board?.Entries ?? Array.Empty<LeaderboardEntry>();
            int me = _board?.Me != null ? _board.Me.CharacterId : 0;
            for (int place = 0; place < _podium.Length; place++)
                BindPodium(_podium[place], place < entries.Length ? entries[place] : null, me);

            _listNote.gameObject.SetActive(_board == null || entries.Length <= 3);
            _listNote.text = _board == null
                ? Loc.Get("lb.loading")
                : entries.Length == 0
                    ? Loc.Get(_friendsOnly ? "lb.no_friends" : "lb.empty")
                    : Loc.Get("lb.no_others");

            for (int index = 3; index < entries.Length; index++)
                AddRow(entries[index], entries[index].CharacterId == me, index - 3);

            BindMine(_board?.Me);
        }

        private void BindPodium(Podium spot, LeaderboardEntry entry, int me)
        {
            spot.Root.gameObject.SetActive(entry != null);
            if (entry == null)
                return;

            // Fixed width, height from the art; the mask above the name strip shows head and shoulders.
            Sprite portrait = CharacterIcons.Portrait((int)entry.Class);
            spot.Portrait.sprite = portrait;
            spot.Portrait.enabled = portrait != null;
            if (portrait != null)
                spot.Portrait.rectTransform.sizeDelta = new Vector2(PortraitWidth, PortraitWidth * portrait.rect.height / portrait.rect.width);
            spot.Name.text = entry.Name;
            spot.Name.color = entry.CharacterId == me ? Gold : TextColor;
            spot.Detail.text = $"{CharacterClassText.Get(entry.Class)} · {Loc.Get("common.level", entry.Level)}";
        }

        private void AddRow(LeaderboardEntry entry, bool mine, int order)
        {
            var row = new GameObject("Row", typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(CanvasGroup))
                .GetComponent<RectTransform>();
            row.SetParent(_list, false);
            row.GetComponent<LayoutElement>().preferredHeight = RowHeight;
            var background = row.GetComponent<Image>();
            background.color = mine
                ? new Color(1f, 0.78f, 0.25f, 0.28f)
                : order % 2 == 0 ? new Color(0f, 0f, 0f, 0.28f) : new Color(0f, 0f, 0f, 0.16f);
            if (mine)
            {
                var outline = row.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(1f, 0.8f, 0.3f, 0.9f);
                outline.effectDistance = new Vector2(2f, -2f);
            }

            // Rank, head icon, then name over class.
            Text rank = AddText(row, entry.Rank.ToString(), 28, TextColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            Place(rank.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(10f, 0f), new Vector2(70f, 0f));
            float head = RowHeight - 12f;
            AddHead(row, (int)entry.Class, 80f, head);

            float textLeft = 80f + head + 14f;
            Text name = AddText(row, entry.Name, 24, mine ? Gold : TextColor, TextAnchor.LowerLeft, FontStyle.Bold);
            Place(name.rectTransform, new Vector2(0f, 0.45f), new Vector2(0.6f, 1f), new Vector2(textLeft, 0f), new Vector2(0f, -2f));
            Text cls = AddText(row, CharacterClassText.Get(entry.Class), 18, QuietColor, TextAnchor.UpperLeft, FontStyle.Normal);
            Place(cls.rectTransform, new Vector2(0f, 0f), new Vector2(0.6f, 0.45f), new Vector2(textLeft, 4f), new Vector2(0f, 0f));

            // Level and the exp bar toward the next level.
            Text level = AddText(row, Loc.Get("common.level", entry.Level), 24, TextColor, TextAnchor.LowerLeft, FontStyle.Bold);
            Place(level.rectTransform, new Vector2(0.6f, 0.5f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(-24f, -4f));
            AddExpBar(row, entry, new Vector2(0.6f, 0f), new Vector2(1f, 0.5f), new Vector2(0f, 12f), new Vector2(-24f, -6f));

            row.GetComponent<CanvasGroup>().alpha = 0f;
            row.gameObject.AddComponent<RowSlideIn>().Delay = order * 0.04f;
            _rows.Add(row.gameObject);
        }

        private void BindMine(LeaderboardEntry mine)
        {
            if (mine == null || mine.Rank <= 0)
            {
                _myRank.text = "-";
                _myDetail.text = _board == null ? string.Empty : Loc.Get("lb.unranked");
                _myBar.fillAmount = 0f;
                _myHead.enabled = false;
                return;
            }

            _myHead.sprite = CharacterIcons.Head((int)mine.Class);
            _myHead.enabled = _myHead.sprite != null;
            _myRank.text = $"#{mine.Rank}";
            _myRank.color = mine.Rank == 1 ? Gold : mine.Rank == 2 ? Silver : mine.Rank == 3 ? Bronze : TextColor;
            _myDetail.text = $"{mine.Name}  ·  {CharacterClassText.Get(mine.Class)}  ·  {Loc.Get("common.level", mine.Level)}  ·  {mine.Exp:N0}/{NextLevelExp(mine):N0} exp";
            _myBar.fillAmount = ExpProgress(mine);
        }

        private static long NextLevelExp(LeaderboardEntry entry) => Math.Max(1, entry.Level) * (long)ExpPerLevelStep;

        private static float ExpProgress(LeaderboardEntry entry) => Mathf.Clamp01(entry.Exp / (float)NextLevelExp(entry));

        // ------------------------------------------------------------------ building

        private void Build(RectTransform root)
        {
            Image dim = AddImage(root, null, new Color(0f, 0f, 0f, 0.7f));
            Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            RectTransform safe = SafeArea.CreateContainer(root);
            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            panel.SetParent(safe, false);
            panel.sizeDelta = new Vector2(1560f, 960f);
            Sliced(panel.GetComponent<Image>(), PanelSpritePath, new Color(0.25f, 0.18f, 0.12f, 0.98f), 0.5f);
            PanelPopIn.Attach(panel.gameObject);

            // Title straight on the frame's plate under the rope (no ornament behind the words).
            Text title = AddText(panel, Loc.Get("lb.title"), 40, new Color(1f, 0.9f, 0.55f), TextAnchor.MiddleCenter, FontStyle.Bold);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-300f, -172f), new Vector2(300f, -82f));

            var close = new GameObject("Close", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            close.SetParent(panel, false);
            Place(close, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-150f, -150f), new Vector2(-78f, -78f));
            var closeImage = close.GetComponent<Image>();
            closeImage.sprite = UnityEngine.Resources.Load<Sprite>(CloseSpritePath);
            closeImage.preserveAspect = true;
            if (closeImage.sprite == null)
                closeImage.color = new Color(0.7f, 0.2f, 0.15f);
            close.GetComponent<Button>().onClick.AddListener(Close);
            ButtonFeedback.Attach(close.GetComponent<Button>());

            // Filter.
            _allButton = AddButton(panel, Loc.Get("lb.all"), new Vector2(-130f, -220f), () => SetFilter(false));
            _friendsButton = AddButton(panel, Loc.Get("home.friends"), new Vector2(130f, -220f), () => SetFilter(true));

            BuildPodium(panel);
            BuildList(panel);
            BuildMine(panel);
        }

        /// <summary>Top: second, first, third from left to right; the first card is taller and wears the crown.</summary>
        private void BuildPodium(RectTransform panel)
        {
            const float gap = 30f;
            _podium[1] = CreateSpot(panel, 1, Silver, -(CardWidth + gap), 15f, 255f);
            _podium[0] = CreateSpot(panel, 0, Gold, 0f, 0f, 275f);
            _podium[2] = CreateSpot(panel, 2, Bronze, CardWidth + gap, 15f, 255f);
        }

        private Podium CreateSpot(RectTransform panel, int place, Color color, float x, float drop, float height)
        {
            const float pad = 14f;
            const float strip = 82f;
            bool champion = place == 0;
            var spot = new Podium();
            spot.Root = new GameObject($"Place{place + 1}", typeof(RectTransform)).GetComponent<RectTransform>();
            spot.Root.SetParent(panel, false);
            // Centre pivot so the pop-in grows from the middle of the card.
            spot.Root.anchorMin = spot.Root.anchorMax = new Vector2(0.5f, 1f);
            spot.Root.sizeDelta = new Vector2(CardWidth, height);
            spot.Root.anchoredPosition = new Vector2(x, -(CardsTop + drop + height / 2f));

            Image card = AddImage(spot.Root, null, Color.white);
            Sliced(card, InsetSpritePath, Color.Lerp(color, Color.black, 0.45f), 1f);
            card.color = Color.Lerp(color, Color.black, 0.45f);
            Stretch(card.rectTransform);

            // Soft light behind second and third only; the champion card stays clean.
            if (!champion)
            {
                spot.Glow = AddImage(spot.Root, UiFx.Glow, new Color(color.r, color.g, color.b, 0.5f));
                Place(spot.Glow.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-120f, -220f), new Vector2(120f, 20f));
            }

            // Portrait from the top of the card down to the name strip.
            var mask = new GameObject("Portrait", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            mask.SetParent(spot.Root, false);
            Place(mask, Vector2.zero, Vector2.one, new Vector2(pad, pad + strip), new Vector2(-pad, -pad));
            spot.Portrait = AddImage(mask, null, Color.white);
            spot.Portrait.rectTransform.anchorMin = spot.Portrait.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            spot.Portrait.rectTransform.pivot = new Vector2(0.5f, 1f);
            spot.Portrait.rectTransform.anchoredPosition = Vector2.zero;

            Image nameStrip = AddImage(spot.Root, null, new Color(0f, 0f, 0f, 0.67f));
            Place(nameStrip.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(pad, pad), new Vector2(-pad, pad + strip));
            spot.Name = AddText(nameStrip.rectTransform, string.Empty, champion ? 30 : 26, TextColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            Place(spot.Name.rectTransform, new Vector2(0f, 0.45f), Vector2.one, Vector2.zero, Vector2.zero);
            spot.Detail = AddText(nameStrip.rectTransform, string.Empty, 20, QuietColor, TextAnchor.MiddleCenter, FontStyle.Normal);
            Place(spot.Detail.rectTransform, Vector2.zero, new Vector2(1f, 0.45f), Vector2.zero, Vector2.zero);

            // Medal in the top-left corner (10x14 pixel art, scaled 5x).
            Image medal = AddImage(spot.Root, UnityEngine.Resources.Load<Sprite>(MedalSpritePath + (place + 1)), color);
            if (medal.sprite != null)
                medal.color = Color.white;
            Place(medal.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(pad, -10f - 70f), new Vector2(pad + 50f, -10f));

            if (champion)
            {
                // Crown sitting on the card's top edge (34x20 pixel art).
                Image crown = AddImage(spot.Root, UnityEngine.Resources.Load<Sprite>(CrownSpritePath), Color.white);
                crown.enabled = crown.sprite != null;
                Place(crown.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-27f, -16f), new Vector2(27f, 16f));
            }

            spot.Root.gameObject.SetActive(false);
            return spot;
        }

        /// <summary>Under the cards, full width: rank 4 and below.</summary>
        private void BuildList(RectTransform panel)
        {
            var scrollObject = new GameObject("List", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            var scrollRect = (RectTransform)scrollObject.transform;
            scrollRect.SetParent(panel, false);
            Place(scrollRect, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(SideInset, ListBottom), new Vector2(-SideInset, -ListTop));
            Sliced(scrollObject.GetComponent<Image>(), InsetSpritePath, new Color(0f, 0f, 0f, 0.35f), 1f);

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            viewport.SetParent(scrollRect, false);
            Stretch(viewport);
            viewport.offsetMin = new Vector2(12f, 10f);
            viewport.offsetMax = new Vector2(-12f, -10f);

            _list = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter))
                .GetComponent<RectTransform>();
            _list.SetParent(viewport, false);
            _list.anchorMin = new Vector2(0f, 1f);
            _list.anchorMax = new Vector2(1f, 1f);
            _list.pivot = new Vector2(0.5f, 1f);
            _list.offsetMin = Vector2.zero;
            _list.offsetMax = Vector2.zero;
            var layout = _list.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            _list.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollObject.GetComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = _list;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            _listNote = AddText(scrollRect, string.Empty, 24, QuietColor, TextAnchor.MiddleCenter, FontStyle.Italic);
            Stretch(_listNote.rectTransform);
        }

        /// <summary>Bottom bar: the player's own rank, always visible.</summary>
        private void BuildMine(RectTransform panel)
        {
            Image bar = AddImage(panel, null, new Color(1f, 0.78f, 0.25f, 0.22f));
            Place(bar.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(SideInset, MineBottom), new Vector2(-SideInset, MineBottom + MineHeight));
            var outline = bar.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.8f, 0.3f, 0.8f);
            outline.effectDistance = new Vector2(2f, -2f);

            Text label = AddText(bar.rectTransform, Loc.Get("lb.your_rank"), 22, QuietColor, TextAnchor.MiddleLeft, FontStyle.Normal);
            Place(label.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(24f, 0f), new Vector2(190f, 0f));
            _myRank = AddText(bar.rectTransform, "-", 36, TextColor, TextAnchor.MiddleLeft, FontStyle.Bold);
            Place(_myRank.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(190f, 0f), new Vector2(280f, 0f));
            _myHead = AddHead(bar.rectTransform, -1, 285f, MineHeight - 14f);
            _myDetail = AddText(bar.rectTransform, string.Empty, 24, TextColor, TextAnchor.MiddleLeft, FontStyle.Normal);
            Place(_myDetail.rectTransform, new Vector2(0f, 0.35f), new Vector2(1f, 1f), new Vector2(355f, 0f), new Vector2(-24f, 0f));
            _myBar = AddBar(bar.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.35f), new Vector2(355f, 10f), new Vector2(-24f, -2f));
        }

        // ------------------------------------------------------------------ helpers

        private void AddExpBar(RectTransform row, LeaderboardEntry entry, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            Image fill = AddBar(row, anchorMin, anchorMax, offsetMin + new Vector2(0f, 6f), offsetMax - new Vector2(150f, 0f));
            fill.fillAmount = ExpProgress(entry);
            Text exp = AddText(row, $"{entry.Exp:N0} exp", 20, QuietColor, TextAnchor.MiddleRight, FontStyle.Normal);
            Place(exp.rectTransform, anchorMin, anchorMax, new Vector2(0f, offsetMin.y), offsetMax);
        }

        /// <summary>Square class head icon, left edge at <paramref name="left"/>, vertically centred; hidden without art.</summary>
        private static Image AddHead(RectTransform parent, int characterClass, float left, float size)
        {
            Image head = AddImage(parent, CharacterIcons.Head(characterClass), Color.white);
            head.rectTransform.anchorMin = head.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            head.rectTransform.pivot = new Vector2(0f, 0.5f);
            head.rectTransform.anchoredPosition = new Vector2(left, 0f);
            head.rectTransform.sizeDelta = new Vector2(size, size);
            head.enabled = head.sprite != null;
            return head;
        }

        /// <summary>A thin bar (dark track + gold fill); returns the fill (set its fillAmount).</summary>
        private static Image AddBar(RectTransform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            Image track = AddImage(parent, null, new Color(0f, 0f, 0f, 0.45f));
            Place(track.rectTransform, anchorMin, anchorMax, offsetMin, offsetMax);
            Image fill = AddImage(track.rectTransform, WhiteSprite(), Gold);
            Stretch(fill.rectTransform);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
            return fill;
        }

        private Button AddButton(RectTransform parent, string label, Vector2 position, Action clicked)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(240f, 70f);
            rect.anchoredPosition = position;
            Sliced(go.GetComponent<Image>(), ButtonSpritePath, new Color(0.55f, 0.35f, 0.15f), 1f);
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(() => clicked());
            ButtonFeedback.Attach(button);
            Text text = AddText(rect, label, 26, TextColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            Stretch(text.rectTransform);
            return button;
        }

        private static void SetToggle(Button button, bool selected)
        {
            if (button != null)
                button.GetComponent<Image>().color = selected ? Color.white : new Color(0.5f, 0.5f, 0.5f);
        }

        private Text AddText(Transform parent, string value, int size, Color color, TextAnchor alignment, FontStyle style)
        {
            var text = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(parent, false);
            text.font = _font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.text = value;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        private static Image AddImage(Transform parent, Sprite sprite, Color color)
        {
            var image = new GameObject("Image", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void Sliced(Image image, string path, Color fallback, float pixelsPerUnit)
        {
            image.sprite = UnityEngine.Resources.Load<Sprite>(path);
            image.type = image.sprite != null && image.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.pixelsPerUnitMultiplier = pixelsPerUnit;
            if (image.sprite == null)
                image.color = fallback;
        }

        private static Sprite _white;

        /// <summary>A plain white sprite (a filled Image needs one).</summary>
        private static Sprite WhiteSprite()
        {
            if (_white != null)
                return _white;

            Texture2D texture = Texture2D.whiteTexture;
            _white = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            return _white;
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

        private static float EaseOutBack(float t)
        {
            const float overshoot = 1.70158f;
            float x = t - 1f;
            return 1f + x * x * ((overshoot + 1f) * x + overshoot);
        }

        private sealed class Podium
        {
            public RectTransform Root;
            public Image Glow;
            public Image Portrait;
            public Text Name;
            public Text Detail;
        }

        /// <summary>A list row fades in after <see cref="Delay"/> (rows appear one after another).</summary>
        private sealed class RowSlideIn : MonoBehaviour
        {
            public float Delay;
            private CanvasGroup _group;
            private float _start = -1f;

            private void LateUpdate()
            {
                if (_start < 0f)
                {
                    _group = GetComponent<CanvasGroup>();
                    _start = Time.unscaledTime + Delay;
                }

                float k = Mathf.Clamp01((Time.unscaledTime - _start) / 0.25f);
                _group.alpha = k;
                if (k >= 1f)
                    enabled = false;
            }
        }
    }
}
