using Gameplay.Stats;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Top-left player card on the Home map: framed portrait (the class head icon sprite),
    /// the name, and full HP / MP bars split like the match head bar. Built once inside the existing CharacterBox
    /// (the parent of HomeController's character Text, whose currency row stays under the card).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomePlayerCard : MonoBehaviour
    {
        private const float PortraitSize = 130f;
        private const float BarsLeft = PortraitSize + 16f;
        private const float BarWidth = 380f;
        // Same look as the match head bar (PlayerHeadBarView on the Player prefab).
        private const float HealthPerSegment = 50f;
        private const float ManaPerSegment = 50f;
        private static readonly Color HealthColor = new Color32(92, 190, 121, 255);
        private static readonly Color ManaColor = new Color32(105, 203, 250, 255);
        private static readonly Color HealthLine = new Color32(28, 105, 44, 255);
        private static readonly Color ManaLine = new Color32(25, 55, 190, 255);
        private static readonly Color BarBack = new Color32(4, 8, 6, 255);
        private static readonly Color FrameColor = new Color32(245, 236, 210, 255);

        private Image _avatar;
        private Text _name;
        private RectTransform _healthFill;
        private RectTransform _manaFill;
        private int _shownClass = -1;

        /// <summary>The card in the box that holds <paramref name="characterText"/> (built on first use).</summary>
        public static HomePlayerCard For(Text characterText)
        {
            Transform box = characterText.transform.parent;
            var card = box.GetComponent<HomePlayerCard>();
            if (card == null)
            {
                card = box.gameObject.AddComponent<HomePlayerCard>();
                card.Build(characterText);
            }

            return card;
        }

        public void Show(string playerName, byte characterClass)
        {
            _name.text = playerName ?? string.Empty;
            if (_shownClass == characterClass)
                return;

            _shownClass = characterClass;
            _avatar.sprite = CharacterIcons.Head(characterClass);
            _avatar.enabled = _avatar.sprite != null;
            var prefab = CharacterPreview.Catalog != null ? CharacterPreview.Catalog.Get(characterClass) : null;
            var stats = prefab != null ? prefab.GetComponentInChildren<CharacterStats>(true) : null;
            SetSegments(_healthFill, stats != null ? CharacterStatRules.GetMaxHealth(stats) : 0f, HealthPerSegment, HealthLine);
            SetSegments(_manaFill, stats != null ? CharacterStatRules.GetMaxMana(stats) : 0f, ManaPerSegment, ManaLine);
        }

        private void Build(Text characterText)
        {
            // No dark box behind the card: portrait + name + bars stand on the map, like the reference.
            var boxImage = GetComponent<Image>();
            if (boxImage != null)
                boxImage.enabled = false;
            var box = (RectTransform)transform;
            box.sizeDelta = new Vector2(BarsLeft + BarWidth + 10f, PortraitSize + 20f);
            // The character Text only anchors the currency row under the card now.
            characterText.text = string.Empty;

            var frame = NewImage("Portrait", transform, FrameColor);
            Place(frame.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(PortraitSize, PortraitSize));
            var inside = NewImage("Inside", frame.transform, new Color32(28, 26, 34, 255));
            Inset(inside.rectTransform, 4f);
            _avatar = NewImage("Avatar", inside.transform, Color.white);
            Inset(_avatar.rectTransform, 4f);
            _avatar.preserveAspect = true;

            _name = new GameObject("Name", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            _name.rectTransform.SetParent(transform, false);
            Place(_name.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(BarsLeft, -14f), new Vector2(BarWidth, 42f));
            _name.font = characterText.font;
            _name.fontSize = 32;
            _name.fontStyle = FontStyle.Bold;
            _name.alignment = TextAnchor.LowerLeft;
            _name.horizontalOverflow = HorizontalWrapMode.Overflow;
            _name.color = new Color32(255, 226, 160, 255);
            _name.raycastTarget = false;
            var outline = _name.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(40, 18, 8, 255);
            outline.effectDistance = new Vector2(2f, -2f);

            _healthFill = NewBar("HpBar", -64f, 24f, HealthColor);
            _manaFill = NewBar("MpBar", -94f, 16f, ManaColor);
        }

        /// <summary>Black bar with a full fill inset by 2 px; returns the fill (ticks go inside it).</summary>
        private RectTransform NewBar(string barName, float top, float height, Color fillColor)
        {
            var back = NewImage(barName, transform, BarBack);
            Place(back.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(BarsLeft, top), new Vector2(BarWidth, height));
            var fill = NewImage("Fill", back.transform, fillColor);
            Inset(fill.rectTransform, 2f);
            return fill.rectTransform;
        }

        private static void SetSegments(RectTransform fill, float max, float perSegment, Color lineColor)
        {
            for (int i = fill.childCount - 1; i >= 0; i--)
                Destroy(fill.GetChild(i).gameObject);
            int lines = max > 0f ? Mathf.Min(20, Mathf.CeilToInt(max / perSegment) - 1) : 0;
            for (int i = 0; i < lines; i++)
            {
                float ratio = (i + 1) * perSegment / max;
                var line = NewImage("Segment", fill, lineColor);
                Place(line.rectTransform, new Vector2(ratio, 0f), new Vector2(ratio, 1f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(3f, 0f));
            }
        }

        private static Image NewImage(string name, Transform parent, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void Inset(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
