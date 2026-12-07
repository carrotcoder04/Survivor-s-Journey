using System;
using Data.Models;
using Network.Messages;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// Thẻ hiện ra khi chạm vào nhân vật của người khác ở sảnh: tên, hệ, cấp và các nút Kết bạn / Nhắn / Đóng.
    /// Chạm ra ngoài thẻ cũng đóng. Dựng bằng code; chỉ hiển thị, việc gửi request do <see cref="HomeController"/> làm.
    /// </summary>
    public sealed class LobbyPlayerMenu : MonoBehaviour
    {
        private Text _title;
        private Text _status;
        private LobbyPlayerInfo _info;

        public event Action<LobbyPlayerInfo> AddFriendRequested;
        public event Action<LobbyPlayerInfo> MessageRequested;
        public event Action Closed;

        /// <summary>Người đang mở thẻ, hoặc 0.</summary>
        public int CurrentId => gameObject.activeSelf && _info != null ? _info.Id : 0;

        public static LobbyPlayerMenu Create(RectTransform canvasRoot, Font font)
        {
            font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            RectTransform safe = SafeArea.CreateContainer(canvasRoot);
            safe.name = "LobbyPlayerMenu";
            var menu = safe.gameObject.AddComponent<LobbyPlayerMenu>();

            // Nền mờ phủ cả màn hình: chạm ra ngoài thẻ thì đóng.
            var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<RectTransform>();
            dim.SetParent(safe, false);
            dim.anchorMin = new Vector2(-1f, -1f);
            dim.anchorMax = new Vector2(2f, 2f);
            dim.offsetMin = dim.offsetMax = Vector2.zero;
            dim.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.35f);
            dim.GetComponent<Button>().onClick.AddListener(menu.Close);

            var card = new GameObject("Card", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            card.SetParent(safe, false);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(720f, 360f);
            var image = card.GetComponent<Image>();
            image.sprite = UnityEngine.Resources.Load<Sprite>("atlas/UI_PromptBG");
            image.type = image.sprite != null && image.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.color = image.sprite != null ? Color.white : new Color(0.15f, 0.1f, 0.08f, 0.95f);

            menu._title = CreateText(card, font, 32, TextAnchor.UpperCenter);
            menu._title.rectTransform.anchorMin = new Vector2(0f, 1f);
            menu._title.rectTransform.anchorMax = new Vector2(1f, 1f);
            menu._title.rectTransform.pivot = new Vector2(0.5f, 1f);
            menu._title.rectTransform.sizeDelta = new Vector2(-64f, 110f);
            menu._title.rectTransform.anchoredPosition = new Vector2(0f, -36f);

            menu._status = CreateText(card, font, 24, TextAnchor.MiddleCenter);
            menu._status.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            menu._status.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            menu._status.rectTransform.sizeDelta = new Vector2(-64f, 60f);
            menu._status.rectTransform.anchoredPosition = new Vector2(0f, -10f);

            CreateButton(card, font, Loc.Get("social.add"), new Vector2(-220f, 70f), () => menu.AddFriendRequested?.Invoke(menu._info));
            CreateButton(card, font, Loc.Get("social.message"), new Vector2(0f, 70f), () => menu.MessageRequested?.Invoke(menu._info));
            CreateButton(card, font, Loc.Get("common.close"), new Vector2(220f, 70f), menu.Close);

            safe.gameObject.SetActive(false);
            return menu;
        }

        public void Show(LobbyPlayerInfo info)
        {
            _info = info;
            _title.text = Loc.Get("home.player_info", info.Name, CharacterClassText.Get((CharacterClass)info.Class), info.Level);
            _status.text = string.Empty;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void SetStatus(string message)
        {
            _status.text = message ?? string.Empty;
        }

        public void Close()
        {
            if (!gameObject.activeSelf)
                return;

            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        /// <summary>Ẩn mà không báo Closed (khi chuyển sang panel khác).</summary>
        public void Hide()
        {
            gameObject.SetActive(false);
        }

        private static Text CreateText(Transform parent, Font font, int size, TextAnchor alignment)
        {
            var text = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(parent, false);
            text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = new Color(1f, 0.94f, 0.82f);
            text.supportRichText = true;
            text.raycastTarget = false;
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return text;
        }

        private static void CreateButton(RectTransform card, Font font, string label, Vector2 position, Action clicked)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(card, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(200f, 76f);
            rect.anchoredPosition = position;
            var image = go.GetComponent<Image>();
            image.sprite = UnityEngine.Resources.Load<Sprite>("atlas/btn_retreat_270x89");
            image.color = image.sprite != null ? Color.white : new Color(0.55f, 0.35f, 0.15f);
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(() => clicked());
            ButtonFeedback.Attach(button);
            Text text = CreateText(rect, font, 26, TextAnchor.MiddleCenter);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            text.text = label;
        }
    }
}
