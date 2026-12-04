using System;
using System.Collections.Generic;
using Localizations;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Bảng chọn ngôn ngữ: lớp phủ tối + thẻ ở giữa màn hình, mỗi ngôn ngữ một nút (lấy từ LanguageManager),
    /// ngôn ngữ đang dùng được tô sáng. Chọn xong thì đổi ngôn ngữ (lưu PlayerPrefs, báo server) rồi đóng.
    /// Dựng bằng code, dùng chung cho màn Đăng nhập và Home.
    /// </summary>
    public sealed class LanguagePicker : MonoBehaviour
    {
        private static readonly Color ActiveColor = new Color(1f, 0.75f, 0.2f);
        private static readonly Color IdleColor = new Color(0.25f, 0.22f, 0.2f, 0.95f);
        private static readonly Color LabelColor = new Color(1f, 0.94f, 0.82f);

        private readonly List<(Language Language, Image Background, Text Label)> _rows =
            new List<(Language, Image, Text)>();

        private Font _font;
        private RectTransform _list;

        /// <summary>Đóng bảng (chọn xong hoặc bấm ra ngoài).</summary>
        public event Action Closed;

        public static LanguagePicker Create(RectTransform canvasRoot, Font font)
        {
            font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var overlay = new GameObject("LanguagePicker", typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)overlay.transform;
            rect.SetParent(canvasRoot, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            overlay.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

            var picker = overlay.AddComponent<LanguagePicker>();
            picker._font = font;
            var overlayButton = overlay.GetComponent<Button>();
            overlayButton.transition = Selectable.Transition.None;
            overlayButton.onClick.AddListener(picker.Close);

            var card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup),
                typeof(ContentSizeFitter)).GetComponent<RectTransform>();
            card.SetParent(rect, false);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(560f, 0f);
            var cardImage = card.GetComponent<Image>();
            cardImage.sprite = UnityEngine.Resources.Load<Sprite>("atlas/UI_PromptBG");
            cardImage.type = cardImage.sprite != null && cardImage.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            cardImage.color = cardImage.sprite != null ? Color.white : new Color(0.15f, 0.1f, 0.08f, 0.97f);
            var layout = card.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(40, 40, 36, 36);
            layout.spacing = 18f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            card.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            // Bấm vào thẻ không đóng bảng.
            cardImage.raycastTarget = true;

            var title = CreateText(card, font, 36, "Title");
            title.fontStyle = FontStyle.Bold;
            title.text = Loc.Get("settings.language");
            title.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f;

            picker._list = new GameObject("Languages", typeof(RectTransform), typeof(VerticalLayoutGroup))
                .GetComponent<RectTransform>();
            picker._list.SetParent(card, false);
            var listLayout = picker._list.GetComponent<VerticalLayoutGroup>();
            listLayout.spacing = 12f;
            listLayout.childControlWidth = true;
            listLayout.childControlHeight = true;
            listLayout.childForceExpandWidth = true;
            listLayout.childForceExpandHeight = false;

            var close = picker.CreateRow(card, Loc.Get("common.close"), picker.Close);
            close.Background.color = new Color(0.45f, 0.18f, 0.15f, 0.95f);

            PanelPopIn.Attach(card.gameObject);
            overlay.SetActive(false);
            // Tiêu đề và nút Đóng đổi theo ngôn ngữ ngay khi chọn.
            SceneTextLocalizer.Localize(overlay);
            return picker;
        }

        /// <summary>Nút "Ngôn ngữ" ở góc trên bên phải của <paramref name="parent"/>, bấm thì mở <paramref name="picker"/>.</summary>
        public static Button CreateOpenButton(RectTransform parent, Font font, LanguagePicker picker, Vector2 position)
        {
            font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go = new GameObject("LanguageButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            rect.sizeDelta = new Vector2(220f, 76f);
            rect.anchoredPosition = position;
            var image = go.GetComponent<Image>();
            image.sprite = UnityEngine.Resources.Load<Sprite>("atlas/btn_retreat_270x89");
            image.color = image.sprite != null ? Color.white : new Color(0.55f, 0.35f, 0.15f);
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(picker.Open);
            ButtonFeedback.Attach(button);

            var label = CreateText(rect, font, 28, "Label");
            label.text = Loc.Get("settings.language");
            SceneTextLocalizer.Localize(go);
            return button;
        }

        public void Open()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            BuildRows();
        }

        public void Close()
        {
            if (!gameObject.activeSelf)
                return;

            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        private void BuildRows()
        {
            foreach (var row in _rows)
            {
                if (row.Background != null)
                    Destroy(row.Background.gameObject);
            }

            _rows.Clear();
            var current = Loc.CurrentType;
            foreach (var language in Loc.Languages)
            {
                if (language == null)
                    continue;

                var captured = language;
                var row = CreateRow(_list, language.Name, () => Choose(captured));
                _rows.Add((language, row.Background, row.Label));
                row.Background.color = language.Type == current ? ActiveColor : IdleColor;
                row.Label.color = language.Type == current ? new Color(0.15f, 0.08f, 0.02f) : LabelColor;
            }
        }

        private void Choose(Language language)
        {
            Loc.SetLanguage(language.Type);
            Close();
        }

        private (Image Background, Text Label) CreateRow(Transform parent, string label, Action clicked)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredHeight = 84f;
            var image = go.GetComponent<Image>();
            image.color = IdleColor;
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(() => clicked?.Invoke());
            ButtonFeedback.Attach(button);

            var text = CreateText((RectTransform)go.transform, _font, 32, "Label");
            text.text = label;
            text.raycastTarget = false;
            return (image, text);
        }

        private static Text CreateText(RectTransform parent, Font font, int size, string name)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(parent, false);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            text.font = font;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = LabelColor;
            text.raycastTarget = false;
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return text;
        }
    }
}
