using System.Collections.Generic;
using System.Text;
using Gameplay.Data;
using Gameplay.Stats;
using Network.Photon;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// In-match sheet behind a "Thuộc tính" button: the passives picked this run (icon, name, level) and the local
    /// character's current stats as the match computes them (backend stats, class multipliers, passives and active
    /// buffs). The fight keeps going; tap the button again or the sheet to close. Built at runtime, presentation only.
    /// </summary>
    public sealed class MatchStatsPanel : MonoBehaviour
    {
        private static readonly Vector2 ButtonPosition = new Vector2(64f, -190f);
        private const float ButtonSize = 84f;
        private const float StripIconSize = 46f;
        private const int StripMaxIcons = 10;
        // Clone atlas sprites under a Resources folder: a round button frame and an open scroll.
        private const string ButtonFramePath = "atlas/btn_spellEpt";
        private const string ButtonIconPath = "atlas/UI_TalentPage";
        private static readonly Vector2 SheetSize = new Vector2(620f, 680f);
        private static readonly Color SheetColor = new Color(0.07f, 0.06f, 0.09f, 0.92f);
        private static readonly Color Accent = new Color(1f, 0.82f, 0.3f);
        private const int PassiveColumns = 6;
        private const float RefreshSeconds = 0.25f;

        private Font _font;
        private RectTransform _sheet;
        private RectTransform _passiveGrid;
        private Text _emptyPassives;
        private Text _statNames;
        private Text _statValues;
        private readonly List<PassiveSlot> _slots = new List<PassiveSlot>();
        private readonly List<PassiveSlot> _strip = new List<PassiveSlot>();
        private RectTransform _stripRoot;
        private float _nextStripRefresh;
        private int _poppedPassive = -1;
        private float _poppedAt = -10f;
        // The pick may reach us a moment after the card lands: the pop waits for the slot to appear.
        private bool _popPending;
        private float _popRequestedAt;

        public static MatchStatsPanel Instance { get; private set; }

        /// <summary>Size (canvas units) of one icon in the row of picked passives.</summary>
        public float SlotSize => StripIconSize;
        private readonly StringBuilder _names = new StringBuilder(256);
        private readonly StringBuilder _values = new StringBuilder(256);
        private float _nextRefresh;

        public static MatchStatsPanel Ensure(Font font)
        {
            var existing = FindFirstObjectByType<MatchStatsPanel>();
            if (existing != null)
                return existing;

            var canvasObject = new GameObject("MatchStats", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 15;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f; // Landscape: the height stays 1080 units on every aspect ratio, wider screens get more width.
            var panel = canvasObject.AddComponent<MatchStatsPanel>();
            Instance = panel;
            panel._font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            panel.Build(SafeArea.CreateContainer((RectTransform)canvasObject.transform));
            return panel;
        }

        private void Build(RectTransform canvas)
        {
            // Round icon button (scroll in a spell frame), top left; the picked passives line up to its right.
            var button = new GameObject("StatsButton", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            button.SetParent(canvas, false);
            button.anchorMin = button.anchorMax = new Vector2(0f, 1f);
            button.sizeDelta = new Vector2(ButtonSize, ButtonSize);
            button.anchoredPosition = ButtonPosition;
            var frame = button.GetComponent<Image>();
            frame.sprite = UnityEngine.Resources.Load<Sprite>(ButtonFramePath);
            frame.color = frame.sprite != null ? Color.white : new Color(0.1f, 0.09f, 0.13f, 0.85f);
            button.GetComponent<Button>().onClick.AddListener(Toggle);
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            icon.rectTransform.SetParent(button, false);
            Stretch(icon.rectTransform, ButtonSize * 0.2f);
            icon.sprite = UnityEngine.Resources.Load<Sprite>(ButtonIconPath);
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            // Picked passives at a glance (icon + level); tapping them opens the sheet too.
            _stripRoot = new GameObject("PickedPassives", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            _stripRoot.SetParent(canvas, false);
            _stripRoot.anchorMin = _stripRoot.anchorMax = new Vector2(0f, 1f);
            _stripRoot.pivot = new Vector2(0f, 0.5f);
            _stripRoot.anchoredPosition = ButtonPosition + new Vector2(ButtonSize * 0.5f + 10f, 0f);
            _stripRoot.sizeDelta = new Vector2(StripMaxIcons * (StripIconSize + 6f), StripIconSize);
            _stripRoot.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            _stripRoot.GetComponent<Button>().onClick.AddListener(Toggle);

            // The sheet, centered; tapping it closes it too.
            _sheet = new GameObject("Sheet", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            _sheet.SetParent(canvas, false);
            _sheet.sizeDelta = SheetSize;
            _sheet.GetComponent<Image>().color = SheetColor;
            _sheet.GetComponent<Button>().onClick.AddListener(Toggle);

            Text title = CreateText(_sheet, "Title", 32, FontStyle.Bold, TextAnchor.MiddleCenter, Accent);
            Row(title.rectTransform, 14f, 44f);
            title.text = Loc.Get("stats.title");

            Text passivesHeader = CreateText(_sheet, "PassivesHeader", 24, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
            Row(passivesHeader.rectTransform, 66f, 32f);
            passivesHeader.text = Loc.Get("stats.passives");

            _passiveGrid = new GameObject("Passives", typeof(RectTransform)).GetComponent<RectTransform>();
            _passiveGrid.SetParent(_sheet, false);
            Row(_passiveGrid, 102f, 196f);
            _emptyPassives = CreateText(_passiveGrid, "Empty", 20, FontStyle.Italic, TextAnchor.MiddleCenter, new Color(0.7f, 0.7f, 0.7f));
            Stretch(_emptyPassives.rectTransform, 0f);
            _emptyPassives.text = Loc.Get("stats.no_passives");

            Text statsHeader = CreateText(_sheet, "StatsHeader", 24, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
            Row(statsHeader.rectTransform, 306f, 32f);
            statsHeader.text = Loc.Get("stats.header");

            _statNames = CreateText(_sheet, "StatNames", 20, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.85f, 0.85f, 0.85f));
            Row(_statNames.rectTransform, 342f, 324f);
            _statValues = CreateText(_sheet, "StatValues", 20, FontStyle.Bold, TextAnchor.UpperRight, Color.white);
            Row(_statValues.rectTransform, 342f, 324f);
            _statNames.lineSpacing = _statValues.lineSpacing = 1.05f;

            _sheet.gameObject.SetActive(false);
        }

        private void Toggle()
        {
            bool open = !_sheet.gameObject.activeSelf;
            _sheet.gameObject.SetActive(open);
            if (open)
                Refresh();
        }

        private void LateUpdate()
        {
            if (_sheet.gameObject.activeSelf && Time.unscaledTime >= _nextRefresh)
                Refresh();
            if (_popPending && Time.unscaledTime - _popRequestedAt > 1.5f)
                _popPending = false;
            if (_popPending || Time.unscaledTime >= _nextStripRefresh)
                RefreshStrip();
            AnimatePop();
        }

        /// <summary>The slot a card just flew into punches out and back (0.3s).</summary>
        private void AnimatePop()
        {
            float t = (Time.unscaledTime - _poppedAt) / 0.3f;
            foreach (PassiveSlot slot in _strip)
            {
                float scale = slot.PassiveId == _poppedPassive && t < 1f ? 1f + 0.5f * Mathf.Sin(t * Mathf.PI) : 1f;
                slot.Root.localScale = Vector3.one * scale;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// World (screen) position where <paramref name="passiveId"/> sits, or will sit once its pick arrives, in the
        /// row of picked passives (the row is ordered by passive id).
        /// </summary>
        public Vector3 GetSlotPosition(int passiveId)
        {
            PlayerProgression local = PlayerProgression.FindLocal();
            int index = 0;
            for (int id = 0; local != null && id < passiveId; id++)
            {
                if (local.GetPassiveStacks(id) > 0)
                    index++;
            }

            index = Mathf.Min(index, StripMaxIcons - 1);
            var local2D = new Vector2(index * (StripIconSize + 6f) + StripIconSize * 0.5f, 0f);
            return _stripRoot.TransformPoint(local2D - new Vector2(_stripRoot.rect.width * _stripRoot.pivot.x, 0f));
        }

        /// <summary>A flying card landed: show its slot right away and make it pop.</summary>
        public void PopPassive(int passiveId)
        {
            _poppedPassive = passiveId;
            _popPending = true;
            _popRequestedAt = Time.unscaledTime;
            RefreshStrip();
        }

        /// <summary>The always-visible row of picked passives next to the button.</summary>
        private void RefreshStrip()
        {
            _nextStripRefresh = Time.unscaledTime + 0.5f;
            PlayerProgression local = PlayerProgression.FindLocal();
            PassiveCatalog catalog = PlayerProgression.Passives;
            int shown = 0;
            for (int id = 0; local != null && catalog != null && id < catalog.Count && shown < StripMaxIcons; id++)
            {
                int stacks = local.GetPassiveStacks(id);
                PassiveDefinition passive = catalog.Get(id);
                if (stacks <= 0 || passive == null)
                    continue;

                PassiveSlot slot = StripSlot(shown++);
                slot.Icon.sprite = passive.icon;
                slot.Icon.enabled = passive.icon != null;
                slot.Level.text = stacks.ToString();
                slot.PassiveId = id;
                if (_popPending && id == _poppedPassive)
                {
                    _popPending = false;
                    _poppedAt = Time.unscaledTime;
                }
            }

            for (int index = shown; index < _strip.Count; index++)
                _strip[index].Root.gameObject.SetActive(false);
        }

        private PassiveSlot StripSlot(int index)
        {
            while (_strip.Count <= index)
            {
                int cell = _strip.Count;
                var icon = new GameObject("Passive", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                icon.rectTransform.SetParent(_stripRoot, false);
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                icon.rectTransform.pivot = new Vector2(0f, 0.5f);
                icon.rectTransform.sizeDelta = new Vector2(StripIconSize, StripIconSize);
                icon.rectTransform.anchoredPosition = new Vector2(cell * (StripIconSize + 6f), 0f);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                Text level = CreateText(icon.rectTransform, "Level", 18, FontStyle.Bold, TextAnchor.LowerRight, Accent);
                Stretch(level.rectTransform, -6f);
                _strip.Add(new PassiveSlot { Root = icon.rectTransform, Icon = icon, Level = level });
            }

            PassiveSlot slot = _strip[index];
            slot.Root.gameObject.SetActive(true);
            return slot;
        }

        private void Refresh()
        {
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            PlayerProgression local = PlayerProgression.FindLocal();
            RefreshPassives(local, PlayerProgression.Passives);
            RefreshStats(local != null && local.Controller != null ? local.Controller.Stats : null);
        }

        private void RefreshPassives(PlayerProgression local, PassiveCatalog catalog)
        {
            int shown = 0;
            for (int id = 0; local != null && catalog != null && id < catalog.Count; id++)
            {
                int stacks = local.GetPassiveStacks(id);
                PassiveDefinition passive = catalog.Get(id);
                if (stacks <= 0 || passive == null)
                    continue;

                PassiveSlot slot = Slot(shown++);
                slot.Icon.sprite = passive.icon;
                slot.Icon.enabled = passive.icon != null;
                slot.Name.text = passive.displayName;
                slot.Level.text = $"{stacks}/{passive.maxStacks}";
            }

            for (int index = shown; index < _slots.Count; index++)
                _slots[index].Root.gameObject.SetActive(false);
            _emptyPassives.gameObject.SetActive(shown == 0);
        }

        private void RefreshStats(CharacterStats stats)
        {
            _names.Clear();
            _values.Clear();
            if (stats != null)
            {
                Line(Loc.Get("stat.max_health"), $"{CharacterStatRules.GetMaxHealth(stats):0}");
                Line(Loc.Get("stat.max_mana"), $"{CharacterStatRules.GetMaxMana(stats):0}");
                Line(Loc.Get("stat.attack"), $"{CharacterStatRules.GetAttack(stats):0.#}");
                Line(Loc.Get("stat.defense"), $"{CharacterStatRules.GetDefense(stats):0.#}");
                Line(Loc.Get("stat.crit_rate"), Percent(CharacterStatRules.GetCritRate(stats)));
                Line(Loc.Get("stat.crit_damage"), Percent(CharacterStatRules.GetCritDamage(stats)));
                Line(Loc.Get("stat.attack_speed"), $"{CharacterStatRules.GetAttackSpeed(stats):0.##}");
                Line(Loc.Get("stat.move_speed"), $"{CharacterStatRules.GetMoveSpeed(stats):0.##}");
                Line(Loc.Get("stat.cooldown"), Percent(CharacterStatRules.GetCooldownReduction(stats)));
                Line(Loc.Get("stat.skill_damage"), Percent(CharacterStatRules.GetSkillDamageMultiplier(stats)));
                Line(Loc.Get("stat.health_regen"), $"{CharacterStatRules.GetHealthRegen(stats):0.#}");
                Line(Loc.Get("stat.mana_regen"), $"{CharacterStatRules.GetManaRegen(stats):0.#}");
                Line(Loc.Get("stat.life_steal"), Percent(CharacterStatRules.GetLifeSteal(stats)));
                Line(Loc.Get("stat.dodge"), Percent(CharacterStatRules.GetDodgeRate(stats)));
            }

            _statNames.text = _names.ToString();
            _statValues.text = _values.ToString();
        }

        private void Line(string name, string value)
        {
            _names.Append(name).Append('\n');
            _values.Append(value).Append('\n');
        }

        private static string Percent(float value) => $"{value * 100f:0.#}%";

        /// <summary>Grid cell <paramref name="index"/> (icon, name, level), created on demand.</summary>
        private PassiveSlot Slot(int index)
        {
            while (_slots.Count <= index)
            {
                int cell = _slots.Count;
                var root = new GameObject("Passive", typeof(RectTransform)).GetComponent<RectTransform>();
                root.SetParent(_passiveGrid, false);
                root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
                root.pivot = new Vector2(0f, 1f);
                root.sizeDelta = new Vector2(92f, 96f);
                root.anchoredPosition = new Vector2(10f + (cell % PassiveColumns) * 96f, -(cell / PassiveColumns) * 100f);

                var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                icon.rectTransform.SetParent(root, false);
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                icon.rectTransform.pivot = new Vector2(0.5f, 1f);
                icon.rectTransform.sizeDelta = new Vector2(56f, 56f);
                icon.preserveAspect = true;
                icon.raycastTarget = false;

                Text level = CreateText(icon.rectTransform, "Level", 16, FontStyle.Bold, TextAnchor.LowerRight, Accent);
                Stretch(level.rectTransform, -4f);
                Text name = CreateText(root, "Name", 15, FontStyle.Normal, TextAnchor.UpperCenter, Color.white);
                name.rectTransform.anchorMin = new Vector2(0f, 0f);
                name.rectTransform.anchorMax = new Vector2(1f, 0f);
                name.rectTransform.pivot = new Vector2(0.5f, 0f);
                name.rectTransform.sizeDelta = new Vector2(0f, 36f);
                _slots.Add(new PassiveSlot { Root = root, Icon = icon, Name = name, Level = level });
            }

            PassiveSlot slot = _slots[index];
            slot.Root.gameObject.SetActive(true);
            return slot;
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
            text.raycastTarget = false;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        /// <summary>A full-width row of the sheet (30px side margins), <paramref name="top"/> below its top edge.</summary>
        private static void Row(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(30f, -top - height);
            rect.offsetMax = new Vector2(-30f, -top);
        }

        private static void Stretch(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        private sealed class PassiveSlot
        {
            public RectTransform Root;
            public Image Icon;
            public Text Name;
            public Text Level;
            public int PassiveId = -1;
        }
    }
}
