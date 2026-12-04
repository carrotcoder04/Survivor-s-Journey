using System;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// A card sliding in at the top of Home when a friend invites us into their waiting room: "X mời bạn vào phòng 123456",
    /// with Join / Ignore; also used to offer going back into a match still running after a drop.
    /// Hides itself after <see cref="VisibleSeconds"/>. Built at runtime; presentation only.
    /// </summary>
    public sealed class RoomInviteToast : MonoBehaviour
    {
        private const float VisibleSeconds = 20f;
        private const float SlideSeconds = 0.25f;

        private RectTransform _card;
        private Text _message;
        private string _code;
        private float _shownAt;
        private bool _isRejoinOffer;

        /// <summary>Join pressed on a friend's invite: the room code.</summary>
        public event Action<string> Accepted;

        /// <summary>Join pressed on a rejoin offer (<see cref="ShowRejoin"/>).</summary>
        public event Action RejoinAccepted;

        public static RoomInviteToast Create(RectTransform canvasRoot, Font font)
        {
            font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            RectTransform safe = SafeArea.CreateContainer(canvasRoot);
            safe.name = "RoomInviteToast";
            var toast = safe.gameObject.AddComponent<RoomInviteToast>();

            toast._card = new GameObject("Card", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            toast._card.SetParent(safe, false);
            toast._card.anchorMin = toast._card.anchorMax = toast._card.pivot = new Vector2(0.5f, 1f);
            toast._card.sizeDelta = new Vector2(900f, 150f);
            var image = toast._card.GetComponent<Image>();
            image.sprite = UnityEngine.Resources.Load<Sprite>("atlas/UI_PromptBG");
            image.type = image.sprite != null && image.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.color = image.sprite != null ? Color.white : new Color(0.15f, 0.1f, 0.08f, 0.95f);

            toast._message = CreateText(toast._card, font, 28, TextAnchor.MiddleLeft);
            toast._message.rectTransform.anchorMin = new Vector2(0f, 0f);
            toast._message.rectTransform.anchorMax = new Vector2(1f, 1f);
            toast._message.rectTransform.offsetMin = new Vector2(32f, 0f);
            toast._message.rectTransform.offsetMax = new Vector2(-400f, 0f);

            CreateButton(toast._card, font, Loc.Get("lobby.join"), new Vector2(-210f, 0f), toast.Accept);
            CreateButton(toast._card, font, Loc.Get("toast.dismiss"), new Vector2(-40f, 0f), toast.Hide, 150f);
            safe.gameObject.SetActive(false);
            return toast;
        }

        public void Show(string fromName, string code)
        {
            _isRejoinOffer = false;
            _code = code;
            _message.text = Loc.Get("toast.invite", fromName, code);
            _shownAt = Time.unscaledTime;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        /// <summary>A match we dropped out of is still running: offer to go back in.</summary>
        public void ShowRejoin(string code)
        {
            _isRejoinOffer = true;
            _code = code;
            _message.text = Loc.Get("toast.rejoin", code);
            _shownAt = Time.unscaledTime;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        private void Accept()
        {
            Hide();
            if (_isRejoinOffer)
                RejoinAccepted?.Invoke();
            else if (!string.IsNullOrEmpty(_code))
                Accepted?.Invoke(_code);
        }

        private void Update()
        {
            float age = Time.unscaledTime - _shownAt;
            if (age > VisibleSeconds)
            {
                Hide();
                return;
            }

            // Slides down from above the screen edge, then stays.
            float k = Mathf.Clamp01(age / SlideSeconds);
            float eased = 1f - (1f - k) * (1f - k);
            _card.anchoredPosition = new Vector2(0f, Mathf.Lerp(170f, -24f, eased));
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

        private static void CreateButton(RectTransform card, Font font, string label, Vector2 position, Action clicked, float width = 180f)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(card, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0.5f);
            rect.sizeDelta = new Vector2(width, 72f);
            rect.anchoredPosition = position;
            var image = go.GetComponent<Image>();
            image.sprite = UnityEngine.Resources.Load<Sprite>("atlas/btn_retreat_270x89");
            image.color = image.sprite != null ? Color.white : new Color(0.55f, 0.35f, 0.15f);
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(() => clicked());
            ButtonFeedback.Attach(button);
            Text text = CreateText(rect, font, 24, TextAnchor.MiddleCenter);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            text.text = label;
        }
    }
}
