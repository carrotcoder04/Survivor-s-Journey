using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// A popup over the whole canvas listing what was just received (opening a chest): a title, the rewards as item slots
    /// that pop in one after another (<see cref="MatchRewardView"/>) and an OK button. Built at runtime; tapping OK or
    /// outside the panel closes it.
    /// </summary>
    public sealed class RewardPopup : MonoBehaviour
    {
        private const float PanelWidth = 900f;
        private const float PanelHeight = 520f;
        private const float PopSeconds = 0.2f;

        private Text _title;
        private MatchRewardView _view;
        private RectTransform _panel;
        private long _gold;
        private readonly List<(int ItemId, int Amount)> _items = new List<(int ItemId, int Amount)>();
        private float _openedAt;

        /// <summary>Shows the rewards on <paramref name="canvas"/>'s root canvas (the popup is created once and reused).</summary>
        public static void Show(Canvas canvas, Font font, string title, long gold, IEnumerable<(int ItemId, int Amount)> items)
        {
            if (canvas == null)
                return;

            Canvas rootCanvas = canvas.rootCanvas;
            RewardPopup popup = rootCanvas.GetComponentInChildren<RewardPopup>(true) ?? Create((RectTransform)rootCanvas.transform, font);
            popup._title.text = title;
            popup._gold = gold;
            popup._items.Clear();
            popup._items.AddRange(items);
            popup._view.ResetAnimation();
            popup._openedAt = Time.unscaledTime;
            popup.transform.SetAsLastSibling();
            popup.gameObject.SetActive(true);
        }

        private static RewardPopup Create(RectTransform parent, Font font)
        {
            font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var root = new GameObject("RewardPopup", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            Stretch(root);
            var popup = root.gameObject.AddComponent<RewardPopup>();

            // Full-screen dimmer; tapping it closes the popup. The panel is a sibling so its taps do not reach it.
            var dimmer = new GameObject("Dimmer", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            dimmer.SetParent(root, false);
            Stretch(dimmer);
            dimmer.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);
            dimmer.GetComponent<Button>().onClick.AddListener(popup.Close);

            RectTransform safe = SafeArea.CreateContainer(root);
            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            panel.SetParent(safe, false);
            panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
            var panelImage = panel.GetComponent<Image>();
            panelImage.color = new Color(0.16f, 0.12f, 0.1f, 0.97f);
            panel.gameObject.AddComponent<Outline>().effectColor = new Color(0.85f, 0.65f, 0.3f, 0.9f);
            popup._panel = panel;

            popup._title = CreateText(panel, "Title", font, 40, new Color(1f, 0.85f, 0.35f));
            popup._title.rectTransform.anchorMin = new Vector2(0f, 1f);
            popup._title.rectTransform.anchorMax = new Vector2(1f, 1f);
            popup._title.rectTransform.pivot = new Vector2(0.5f, 1f);
            popup._title.rectTransform.sizeDelta = new Vector2(0f, 70f);
            popup._title.rectTransform.anchoredPosition = new Vector2(0f, -20f);

            popup._view = MatchRewardView.Create(panel, font, 110f, PanelHeight - 110f);
            popup._view.HideHint();

            var button = new GameObject("Ok", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            button.SetParent(panel, false);
            button.anchorMin = button.anchorMax = new Vector2(0.5f, 0f);
            button.pivot = new Vector2(0.5f, 0f);
            button.sizeDelta = new Vector2(240f, 70f);
            button.anchoredPosition = new Vector2(0f, 24f);
            button.GetComponent<Image>().color = new Color(0.85f, 0.6f, 0.2f);
            button.GetComponent<Button>().onClick.AddListener(popup.Close);
            Text label = CreateText(button, "Label", font, 30, Color.white);
            Stretch(label.rectTransform);
            label.text = Loc.Get("reward.claim");
            return popup;
        }

        private void Update()
        {
            // The view animates from the time it is first shown, so it is refreshed every frame while open.
            _view.Show(_gold, _items);
            float t = Mathf.Clamp01((Time.unscaledTime - _openedAt) / PopSeconds);
            _panel.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, 1f - (1f - t) * (1f - t));
        }

        private void Close()
        {
            gameObject.SetActive(false);
        }

        private static Text CreateText(Transform parent, string name, Font font, int size, Color color)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(parent, false);
            text.font = font;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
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
    }
}
