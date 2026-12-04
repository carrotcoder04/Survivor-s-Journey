using System.Collections.Generic;
using Network.Photon;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// End-of-match summary under the result panel: one row per player with damage dealt, healing done and kills,
    /// the MVP (best <see cref="PlayerProgression.SummaryScore"/>) marked, and a "Khen" button to praise one teammate
    /// (once per match; the server counts it in <see cref="PlayerProgression.Praise"/>). Reads replicated values only.
    /// Built at runtime next to the result panel; presentation only.
    /// </summary>
    public sealed class MatchSummaryView : MonoBehaviour
    {
        private const float HeaderHeight = 40f;
        private const float RowHeight = 52f;
        private static readonly float[] Columns = { 0.36f, 0.16f, 0.14f, 0.12f, 0.22f };
        private static readonly Color PanelColor = new Color(0.06f, 0.05f, 0.08f, 0.88f);
        private static readonly Color HeaderColor = new Color(1f, 0.82f, 0.3f);
        private static readonly Color MvpColor = new Color(1f, 0.78f, 0.2f);
        private static readonly Color LocalRowColor = new Color(1f, 1f, 1f, 0.1f);

        private Font _font;
        private readonly List<Row> _rows = new List<Row>();
        private readonly List<PlayerProgression> _sorted = new List<PlayerProgression>();
        // The teammate we praised this match (one praise per player); reset for a new director.
        private PlayerProgression _praised;
        private MatchDirector _praiseDirector;

        /// <summary>Panel of <paramref name="size"/> with its top centre at <paramref name="topCenter"/> (centre-anchored).</summary>
        public static MatchSummaryView Create(RectTransform parent, Font font, Vector2 topCenter, Vector2 size)
        {
            var root = new GameObject("MatchSummary", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 1f);
            root.anchoredPosition = topCenter;
            root.sizeDelta = size;
            root.GetComponent<Image>().color = PanelColor;
            var view = root.gameObject.AddComponent<MatchSummaryView>();
            view._font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            view.Build(root);
            root.gameObject.SetActive(false);
            return view;
        }

        public void Show(MatchDirector director)
        {
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);

            if (_praiseDirector != director)
            {
                _praiseDirector = director;
                _praised = null;
            }

            _sorted.Clear();
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player != null && player.Object != null && player.Object.IsValid)
                    _sorted.Add(player);
            }

            _sorted.Sort((a, b) => b.SummaryScore.CompareTo(a.SummaryScore));
            for (int index = 0; index < _rows.Count; index++)
            {
                Row row = _rows[index];
                bool used = index < _sorted.Count;
                row.Root.gameObject.SetActive(used);
                if (used)
                    Fill(row, _sorted[index], index == 0 && _sorted[index].SummaryScore > 0f, director);
            }
        }

        public void Hide()
        {
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        private void Fill(Row row, PlayerProgression player, bool mvp, MatchDirector director)
        {
            bool local = player.Object.HasInputAuthority;
            row.Player = player;
            row.Root.GetComponent<Image>().color = local ? LocalRowColor : new Color(0f, 0f, 0f, 0f);
            string name = local ? Loc.Get("common.you_suffix", ResolveName(player)) : ResolveName(player);
            if (player.IsDisconnected)
                name = Loc.Get("common.name_disconnected", name);
            row.Name.text = mvp ? $"<color=#{ColorUtility.ToHtmlStringRGB(MvpColor)}>★ MVP</color>  {name}" : name;
            row.Damage.text = player.DamageDealt.ToString("N0");
            row.Healing.text = player.HealingDone.ToString("N0");
            row.Kills.text = player.Kills.ToString("N0");
            row.PraiseCount.text = player.Praise > 0 ? $"x{player.Praise}" : string.Empty;

            // One praise per match, for a teammate.
            bool canPraise = !local && _praised == null && director != null;
            row.PraiseButton.gameObject.SetActive(!local);
            row.PraiseButton.interactable = canPraise;
            row.PraiseLabel.text = Loc.Get(_praised == player ? "match.praised" : "match.praise");
        }

        private void Praise(Row row)
        {
            MatchDirector director = MatchDirector.Active;
            if (_praised != null || row.Player == null || director == null)
                return;

            _praised = row.Player;
            director.RequestPraise(row.Player);
            UiFx.Punch((RectTransform)row.PraiseButton.transform);
        }

        private static string ResolveName(PlayerProgression player)
        {
            LobbyManager lobby = FusionLauncher.Active != null ? FusionLauncher.Active.LobbyManager : null;
            if (lobby == null || lobby.Object == null || !lobby.Object.IsValid)
                return Loc.Get("common.player");

            int slot = lobby.FindSlotByCharacterId(player.ServerCharacterId);
            if (slot < 0)
                slot = lobby.FindSlot(player.Object.InputAuthority);
            return lobby.TryGetPlayer(slot, out LobbyPlayerData data)
                ? data.NickName.ToString().Replace("<", string.Empty).Replace(">", string.Empty)
                : Loc.Get("common.player");
        }

        // ---------------------------------------------------------------- build

        private void Build(RectTransform root)
        {
            var header = new GameObject("Header", typeof(RectTransform)).GetComponent<RectTransform>();
            header.SetParent(root, false);
            PlaceRow(header, 8f, HeaderHeight);
            string[] titles =
            {
                Loc.Get("common.player"), Loc.Get("match.damage"), Loc.Get("match.healing"), Loc.Get("match.kills"),
                Loc.Get("match.praise")
            };
            for (int column = 0; column < titles.Length; column++)
            {
                Text title = Cell(header, column, 22, FontStyle.Bold, HeaderColor);
                title.text = titles[column];
            }

            for (int index = 0; index < LobbyManager.MaxPlayers; index++)
            {
                var rowRoot = new GameObject("Row", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                rowRoot.SetParent(root, false);
                PlaceRow(rowRoot, 8f + HeaderHeight + index * RowHeight, RowHeight - 4f);
                rowRoot.GetComponent<Image>().raycastTarget = false;

                var row = new Row { Root = rowRoot };
                row.Name = Cell(rowRoot, 0, 24, FontStyle.Bold, Color.white);
                row.Name.alignment = TextAnchor.MiddleLeft;
                row.Damage = Cell(rowRoot, 1, 24, FontStyle.Normal, new Color(1f, 0.6f, 0.45f));
                row.Healing = Cell(rowRoot, 2, 24, FontStyle.Normal, new Color(0.5f, 1f, 0.55f));
                row.Kills = Cell(rowRoot, 3, 24, FontStyle.Normal, Color.white);

                // Praise column: count, then the button.
                RectTransform praise = ColumnRect(rowRoot, 4);
                row.PraiseCount = CreateText(praise, "Count", 22, FontStyle.Bold, MvpColor);
                row.PraiseCount.alignment = TextAnchor.MiddleLeft;
                row.PraiseCount.rectTransform.anchorMin = new Vector2(0f, 0f);
                row.PraiseCount.rectTransform.anchorMax = new Vector2(0.3f, 1f);
                row.PraiseCount.rectTransform.offsetMin = row.PraiseCount.rectTransform.offsetMax = Vector2.zero;

                var button = new GameObject("Praise", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
                button.SetParent(praise, false);
                button.anchorMin = new Vector2(0.32f, 0.08f);
                button.anchorMax = new Vector2(1f, 0.92f);
                button.offsetMin = button.offsetMax = Vector2.zero;
                var image = button.GetComponent<Image>();
                image.sprite = UnityEngine.Resources.Load<Sprite>("atlas/btn_retreat_270x89");
                image.type = image.sprite != null && image.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                image.color = image.sprite != null ? Color.white : new Color(0.55f, 0.35f, 0.15f);
                row.PraiseButton = button.GetComponent<Button>();
                Row captured = row;
                row.PraiseButton.onClick.AddListener(() => Praise(captured));
                ButtonFeedback.Attach(row.PraiseButton);
                row.PraiseLabel = CreateText(button, "Label", 20, FontStyle.Bold, new Color(1f, 0.94f, 0.82f));
                Stretch(row.PraiseLabel.rectTransform);
                row.PraiseLabel.text = "Khen";

                rowRoot.gameObject.SetActive(false);
                _rows.Add(row);
            }
        }

        private static void PlaceRow(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(16f, -(top + height));
            rect.offsetMax = new Vector2(-16f, -top);
        }

        private static RectTransform ColumnRect(RectTransform row, int column)
        {
            float start = 0f;
            for (int index = 0; index < column; index++)
                start += Columns[index];

            var rect = new GameObject("Column", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(row, false);
            rect.anchorMin = new Vector2(start, 0f);
            rect.anchorMax = new Vector2(start + Columns[column], 1f);
            rect.offsetMin = new Vector2(4f, 0f);
            rect.offsetMax = new Vector2(-4f, 0f);
            return rect;
        }

        private Text Cell(RectTransform row, int column, int size, FontStyle style, Color color)
        {
            Text text = CreateText(ColumnRect(row, column), "Cell", size, style, color);
            Stretch(text.rectTransform);
            text.alignment = column == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            return text;
        }

        private Text CreateText(Transform parent, string name, int size, FontStyle style, Color color)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(parent, false);
            text.font = _font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private sealed class Row
        {
            public RectTransform Root;
            public Text Name;
            public Text Damage;
            public Text Healing;
            public Text Kills;
            public Text PraiseCount;
            public Button PraiseButton;
            public Text PraiseLabel;
            public PlayerProgression Player;
        }
    }
}
