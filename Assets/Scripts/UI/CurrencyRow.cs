using System.Collections.Generic;
using Data.Models;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Currency amounts drawn as icon + number (gold coin, diamond) instead of the words "Vàng" / "Kim cương". Legacy
    /// Text cannot inline sprites, so the row is a small horizontal layout built next to an existing Text and styled
    /// like it: <see cref="Overlay"/> replaces the Text's content, <see cref="Below"/> adds a line under it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CurrencyRow : MonoBehaviour
    {
        // Clone atlas sprites live under a Resources folder (Assets/Clone/PhysicsMaterial2D/Resources/atlas).
        private const string GoldIconPath = "atlas/Icon_Coin";
        private const string GemIconPath = "atlas/Icon_Diamond";
        private const string RowName = "CurrencyRow";
        private const float IconScale = 1.25f;
        private const float GapBetweenCurrencies = 0.9f;

        private static Sprite _goldIcon;
        private static Sprite _gemIcon;

        private Text _style;
        private Text _goldText;
        private Text _gemText;
        // Amounts on screen, counting up or down to the target, so a reward or a purchase rolls the number.
        private float _shownGold = -1f;
        private float _shownGem = -1f;
        private long _targetGold;
        private long _targetGem;
        private float _flashUntil;
        private Color _flashColor;
        private readonly List<GameObject> _parts = new List<GameObject>();

        /// <summary>Row covering <paramref name="text"/> (its own content is cleared), aligned like it.</summary>
        public static CurrencyRow Overlay(Text text)
        {
            CurrencyRow row = GetOrCreate(text, out RectTransform rect);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            text.text = string.Empty;
            return row;
        }

        /// <summary>Row as an extra line right under <paramref name="text"/>'s rect; the text keeps its own content.</summary>
        public static CurrencyRow Below(Text text)
        {
            CurrencyRow row = GetOrCreate(text, out RectTransform rect);
            float height = text.fontSize * 1.4f;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(0f, -height);
            rect.offsetMax = Vector2.zero;
            return row;
        }

        /// <summary>"[coin] 1,200   [diamond] 35".</summary>
        public void SetBalance(long gold, long gem)
        {
            Clear();
            bool first = _shownGold < 0f;
            if (!first && (gold != _targetGold || gem != _targetGem))
            {
                bool gained = gold + gem > _targetGold + _targetGem;
                _flashColor = gained ? new Color(0.55f, 1f, 0.55f) : new Color(1f, 0.5f, 0.45f);
                _flashUntil = Time.unscaledTime + 0.9f;
            }

            _targetGold = gold;
            _targetGem = gem;
            if (first)
            {
                _shownGold = gold;
                _shownGem = gem;
            }

            AddIcon(CurrencyType.Gold);
            _goldText = AddText($"{Mathf.RoundToInt(_shownGold):N0}");
            AddGap();
            AddIcon(CurrencyType.Gem);
            _gemText = AddText($"{Mathf.RoundToInt(_shownGem):N0}");
        }

        private void Update()
        {
            if (_goldText == null || _gemText == null)
                return;

            bool counting = !Mathf.Approximately(_shownGold, _targetGold) || !Mathf.Approximately(_shownGem, _targetGem);
            if (counting)
            {
                float step = 1f - Mathf.Pow(0.002f, Time.unscaledDeltaTime);
                _shownGold = Approach(_shownGold, _targetGold, step);
                _shownGem = Approach(_shownGem, _targetGem, step);
                _goldText.text = $"{Mathf.RoundToInt(_shownGold):N0}";
                _gemText.text = $"{Mathf.RoundToInt(_shownGem):N0}";
            }

            // The numbers glow green (gained) or red (spent) while they roll, then settle back to their colour.
            float flash = Mathf.Clamp01((_flashUntil - Time.unscaledTime) / 0.9f);
            Color color = Color.Lerp(_style.color, _flashColor, flash);
            _goldText.color = color;
            _gemText.color = color;
        }

        private static float Approach(float shown, long target, float step)
        {
            float next = Mathf.Lerp(shown, target, step);
            return Mathf.Abs(next - target) < 0.5f ? target : next;
        }

        /// <summary>"prefix [icon] amount suffix", e.g. "Tổng: [coin] 300".</summary>
        public void SetAmount(string prefix, long amount, CurrencyType currency, string suffix = "")
        {
            Clear();
            if (!string.IsNullOrEmpty(prefix))
                AddText(prefix);
            AddIcon(currency);
            AddText($"{amount:N0}{suffix}");
        }

        public void Clear()
        {
            foreach (GameObject part in _parts)
            {
                if (part != null)
                    Destroy(part);
            }

            _parts.Clear();
        }

        private static CurrencyRow GetOrCreate(Text text, out RectTransform rect)
        {
            Transform existing = text.transform.Find(RowName);
            CurrencyRow row = existing != null ? existing.GetComponent<CurrencyRow>() : null;
            if (row == null)
            {
                var created = new GameObject(RowName, typeof(RectTransform), typeof(HorizontalLayoutGroup));
                created.transform.SetParent(text.transform, false);
                row = created.AddComponent<CurrencyRow>();
                var layout = created.GetComponent<HorizontalLayoutGroup>();
                layout.childAlignment = ToLayoutAlignment(text.alignment);
                layout.childControlWidth = true;
                layout.childControlHeight = true;
                layout.childForceExpandWidth = false;
                layout.childForceExpandHeight = false;
                layout.spacing = text.fontSize * 0.25f;
            }

            row._style = text;
            rect = (RectTransform)row.transform;
            return row;
        }

        private void AddIcon(CurrencyType currency)
        {
            var icon = new GameObject(currency == CurrencyType.Gem ? "GemIcon" : "GoldIcon", typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(transform, false);
            var image = icon.GetComponent<Image>();
            image.sprite = LoadIcon(currency);
            image.preserveAspect = true;
            image.raycastTarget = false;
            float size = _style.fontSize * IconScale;
            var layout = icon.AddComponent<LayoutElement>();
            layout.preferredWidth = size;
            layout.preferredHeight = size;
            _parts.Add(icon);
        }

        private Text AddText(string value)
        {
            var label = new GameObject("Amount", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(transform, false);
            var text = label.GetComponent<Text>();
            text.font = _style.font;
            text.fontSize = _style.fontSize;
            text.fontStyle = _style.fontStyle;
            text.color = _style.color;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = value;
            CopyEffects(_style.gameObject, label);
            _parts.Add(label);
            return text;
        }

        private void AddGap()
        {
            var gap = new GameObject("Gap", typeof(RectTransform), typeof(LayoutElement));
            gap.transform.SetParent(transform, false);
            gap.GetComponent<LayoutElement>().preferredWidth = _style.fontSize * GapBetweenCurrencies;
            _parts.Add(gap);
        }

        /// <summary>Outline / Shadow of the original text, so the numbers read the same on busy backgrounds.</summary>
        private static void CopyEffects(GameObject from, GameObject to)
        {
            foreach (Shadow effect in from.GetComponents<Shadow>())
            {
                Shadow copy = effect is Outline ? to.AddComponent<Outline>() : to.AddComponent<Shadow>();
                copy.effectColor = effect.effectColor;
                copy.effectDistance = effect.effectDistance;
                copy.useGraphicAlpha = effect.useGraphicAlpha;
            }
        }

        private static Sprite LoadIcon(CurrencyType currency)
        {
            if (currency == CurrencyType.Gem)
                return _gemIcon != null ? _gemIcon : _gemIcon = UnityEngine.Resources.Load<Sprite>(GemIconPath);

            return _goldIcon != null ? _goldIcon : _goldIcon = UnityEngine.Resources.Load<Sprite>(GoldIconPath);
        }

        private static TextAnchor ToLayoutAlignment(TextAnchor alignment)
        {
            switch (alignment)
            {
                case TextAnchor.UpperLeft:
                case TextAnchor.MiddleLeft:
                case TextAnchor.LowerLeft:
                    return TextAnchor.MiddleLeft;
                case TextAnchor.UpperRight:
                case TextAnchor.MiddleRight:
                case TextAnchor.LowerRight:
                    return TextAnchor.MiddleRight;
                default:
                    return TextAnchor.MiddleCenter;
            }
        }
    }
}
