using Gameplay.Data;
using Network.Photon;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// Level-up passive choice: while the local player has a choice owed, three upright cards like playing cards (name,
    /// big icon, next level, description) are dealt under the top bar; tapping one sends the choice to the server. The
    /// fight keeps going meanwhile. Built at runtime on its own overlay canvas (presentation only).
    /// </summary>
    public sealed class PassiveChoicePanel : MonoBehaviour
    {
        private static readonly Vector2 CardSize = new Vector2(210f, 300f);
        private const float CardSpacing = 22f;
        private const float TopOffset = 165f;
        private const float DealSeconds = 0.38f;
        private const float DealStagger = 0.12f;
        private const float RiseDistance = 160f;
        private const float ShineSeconds = 0.45f;
        private const float OutroSeconds = 0.4f;
        private static readonly Color InnerBorderColor = new Color(1f, 0.82f, 0.3f, 0.35f);
        private static readonly Color CardColor = new Color(0.08f, 0.07f, 0.1f, 0.88f);
        private static readonly Color BorderColor = new Color(1f, 0.82f, 0.3f, 1f);

        private RectTransform _root;
        private Text _title;
        private Font _font;
        private readonly Card[] _cards = new Card[PlayerProgression.PassiveOfferSize];
        private float _shownAt;
        // The offer a card was tapped on: further taps wait until the server sends the next offer.
        private int _chosenOffer = -1;
        private int _shownOffer = -1;
        private int _chosenSlot = -1;
        private float _chosenAt = -10f;
        private Flyer _flyer;
        private const float FlySeconds = 0.6f;

        public static PassiveChoicePanel Ensure(Font font)
        {
            var existing = FindFirstObjectByType<PassiveChoicePanel>();
            if (existing != null)
                return existing;

            var canvasObject = new GameObject("PassiveChoice", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f; // Landscape: the height stays 1080 units on every aspect ratio, wider screens get more width.
            var panel = canvasObject.AddComponent<PassiveChoicePanel>();
            panel._font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            panel.Build(SafeArea.CreateContainer((RectTransform)canvasObject.transform));
            return panel;
        }

        private void Build(RectTransform canvas)
        {
            _root = new GameObject("Cards", typeof(RectTransform)).GetComponent<RectTransform>();
            _root.SetParent(canvas, false);
            _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 1f);
            _root.pivot = new Vector2(0.5f, 1f);
            _root.anchoredPosition = new Vector2(0f, -TopOffset);

            _title = CreateText(_root, "Title", 30, FontStyle.Bold, TextAnchor.MiddleCenter, BorderColor);
            _title.rectTransform.sizeDelta = new Vector2(900f, 40f);
            _title.rectTransform.anchoredPosition = new Vector2(0f, 10f);

            float totalWidth = CardSize.x * _cards.Length + CardSpacing * (_cards.Length - 1);
            for (int slot = 0; slot < _cards.Length; slot++)
            {
                float x = -totalWidth * 0.5f + CardSize.x * 0.5f + slot * (CardSize.x + CardSpacing);
                _cards[slot] = CreateCard(slot, new Vector2(x, -30f - CardSize.y * 0.5f));
            }

            _root.gameObject.SetActive(false);
        }

        private Card CreateCard(int slot, Vector2 position)
        {
            var border = new GameObject($"Card{slot}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(CanvasGroup)).GetComponent<RectTransform>();
            border.SetParent(_root, false);
            border.sizeDelta = CardSize;
            border.anchoredPosition = position;
            var borderImage = border.GetComponent<Image>();
            borderImage.color = BorderColor;
            var button = border.GetComponent<Button>();
            button.targetGraphic = borderImage;
            int captured = slot;
            button.onClick.AddListener(() => Choose(captured));

            var body = new GameObject("Body", typeof(RectTransform), typeof(Image), typeof(RectMask2D)).GetComponent<RectTransform>();
            body.SetParent(border, false);
            body.anchorMin = Vector2.zero;
            body.anchorMax = Vector2.one;
            body.offsetMin = new Vector2(3f, 3f);
            body.offsetMax = new Vector2(-3f, -3f);
            var bodyImage = body.GetComponent<Image>();
            bodyImage.color = CardColor;
            bodyImage.raycastTarget = false;

            // Playing-card layout, top to bottom: name, framed icon, next level, description.
            Text name = CreateText(body, "Name", 26, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            Place(name.rectTransform, 12f, 36f);

            var frame = new GameObject("IconFrame", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            frame.rectTransform.SetParent(body, false);
            frame.rectTransform.anchorMin = frame.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            frame.rectTransform.pivot = new Vector2(0.5f, 1f);
            frame.rectTransform.sizeDelta = new Vector2(124f, 124f);
            frame.rectTransform.anchoredPosition = new Vector2(0f, -56f);
            frame.color = InnerBorderColor;
            frame.raycastTarget = false;

            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            icon.rectTransform.SetParent(frame.rectTransform, false);
            icon.rectTransform.anchorMin = Vector2.zero;
            icon.rectTransform.anchorMax = Vector2.one;
            icon.rectTransform.offsetMin = new Vector2(6f, 6f);
            icon.rectTransform.offsetMax = new Vector2(-6f, -6f);
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            Text stacks = CreateText(body, "Stacks", 20, FontStyle.Bold, TextAnchor.MiddleCenter, BorderColor);
            Place(stacks.rectTransform, 186f, 28f);
            Text description = CreateText(body, "Description", 18, FontStyle.Normal, TextAnchor.UpperCenter, new Color(0.88f, 0.88f, 0.88f));
            Place(description.rectTransform, 216f, 72f);
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            description.verticalOverflow = VerticalWrapMode.Truncate;

            // A slanted light bar that sweeps across the card once it lands (clipped by the body's RectMask2D).
            var shine = new GameObject("Shine", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            shine.rectTransform.SetParent(body, false);
            shine.rectTransform.sizeDelta = new Vector2(46f, CardSize.y * 1.6f);
            shine.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -22f);
            shine.color = new Color(1f, 1f, 1f, 0f);
            shine.raycastTarget = false;

            return new Card
            {
                Root = border, Group = border.GetComponent<CanvasGroup>(), Border = borderImage, Shine = shine,
                Home = position, Icon = icon, Name = name, Stacks = stacks, Description = description
            };
        }

        /// <summary>A full-width row of the card, <paramref name="top"/> pixels below its top edge.</summary>
        private static void Place(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(10f, -top - height);
            rect.offsetMax = new Vector2(-10f, -top);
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

        private void LateUpdate()
        {
            PlayerProgression local = PlayerProgression.FindLocal();
            PassiveCatalog catalog = PlayerProgression.Passives;
            bool outro = Time.unscaledTime - _chosenAt < OutroSeconds;
            bool show = outro || (local != null && catalog != null && local.HasPassiveOffer && !IsDead(local));
            if (_root.gameObject.activeSelf != show)
            {
                _root.gameObject.SetActive(show);
                if (show)
                    _shownAt = Time.unscaledTime;
            }

            if (!show)
                return;

            // The picked card plays its outro on the offer it was shown with; then the next offer is dealt.
            if (outro)
            {
                AnimateOutro(Time.unscaledTime - _chosenAt);
                return;
            }

            int offer = OfferKey(local);
            if (offer != _shownOffer)
            {
                _shownOffer = offer;
                _shownAt = Time.unscaledTime;
            }

            float elapsed = Time.unscaledTime - _shownAt;
            _root.anchoredPosition = new Vector2(0f, -TopOffset);
            _title.color = WithAlpha(BorderColor, Mathf.Clamp01(elapsed / 0.25f));
            for (int slot = 0; slot < _cards.Length; slot++)
                AnimateDeal(_cards[slot], elapsed - slot * DealStagger, slot);

            _title.text = local.PassivePicks > 1
                ? Loc.Get("passive.choose_left", local.PassivePicks)
                : Loc.Get("passive.choose");
            for (int slot = 0; slot < _cards.Length; slot++)
                Bind(_cards[slot], catalog, local, local.GetOfferedPassive(slot));
        }

        /// <summary>
        /// Deal: the card rises from below, tilted and small, overshoots and settles (ease-out-back) while fading in;
        /// once it lands a light bar sweeps across it, then its border keeps a soft pulse.
        /// </summary>
        private static void AnimateDeal(Card card, float time, int slot)
        {
            float t = Mathf.Clamp01(time / DealSeconds);
            float ease = EaseOutBack(t);
            float tilt = (slot - 1) * 10f + (slot == 1 ? 6f : 0f);
            card.Root.anchoredPosition = card.Home + new Vector2(0f, -RiseDistance * (1f - ease));
            card.Root.localScale = Vector3.one * Mathf.LerpUnclamped(0.6f, 1f, ease);
            card.Root.localRotation = Quaternion.Euler(0f, 0f, tilt * (1f - t));
            card.Group.alpha = Mathf.Clamp01(t * 2.5f);
            card.Group.interactable = t >= 1f;

            float shineTime = (time - DealSeconds) / ShineSeconds;
            if (shineTime > 0f && shineTime < 1f)
            {
                float x = Mathf.Lerp(-CardSize.x, CardSize.x, shineTime);
                card.Shine.rectTransform.anchoredPosition = new Vector2(x, 0f);
                card.Shine.color = new Color(1f, 1f, 1f, 0.35f * Mathf.Sin(shineTime * Mathf.PI));
            }
            else
            {
                card.Shine.color = new Color(1f, 1f, 1f, 0f);
            }

            float glow = t >= 1f ? 0.5f + 0.5f * Mathf.Sin((time - DealSeconds) * 4f + slot) : 1f;
            card.Border.color = Color.Lerp(BorderColor, Color.white, 0.35f * glow);
        }

        /// <summary>The picked card pops and lifts away, the others drop and fade.</summary>
        private void AnimateOutro(float time)
        {
            float t = Mathf.Clamp01(time / OutroSeconds);
            _title.color = WithAlpha(BorderColor, 1f - t);
            for (int slot = 0; slot < _cards.Length; slot++)
            {
                Card card = _cards[slot];
                card.Group.interactable = false;
                card.Root.localRotation = Quaternion.identity;
                card.Shine.color = new Color(1f, 1f, 1f, 0f);
                if (slot == _chosenSlot)
                {
                    float pop = t < 0.3f ? Mathf.Lerp(1f, 1.15f, t / 0.3f) : Mathf.Lerp(1.15f, 1.05f, (t - 0.3f) / 0.7f);
                    card.Root.localScale = Vector3.one * pop;
                    card.Root.anchoredPosition = card.Home + new Vector2(0f, 40f * t);
                    card.Border.color = Color.Lerp(Color.white, BorderColor, t);
                    card.Icon.enabled = false; // the icon is flying to the HUD (see Flyer)
                    card.Group.alpha = t < 0.3f ? 1f : 1f - (t - 0.3f) / 0.7f;
                }
                else
                {
                    card.Root.localScale = Vector3.one * Mathf.Lerp(1f, 0.85f, t);
                    card.Root.anchoredPosition = card.Home + new Vector2(0f, -60f * t);
                    card.Group.alpha = 1f - t;
                }
            }
        }

        private static float EaseOutBack(float t)
        {
            const float overshoot = 1.70158f;
            float x = t - 1f;
            return 1f + x * x * ((overshoot + 1f) * x + overshoot);
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static bool IsDead(PlayerProgression local)
        {
            return local.Controller != null && local.Controller.Vitals != null && local.Controller.Vitals.IsDead;
        }

        private static void Bind(Card card, PassiveCatalog catalog, PlayerProgression local, int id)
        {
            PassiveDefinition passive = catalog.Get(id);
            card.Root.gameObject.SetActive(passive != null);
            if (passive == null)
                return;

            card.Icon.sprite = passive.icon;
            card.Icon.enabled = passive.icon != null;
            card.Name.text = passive.displayName;
            card.Description.text = passive.description;
            card.Stacks.text = Loc.Get("passive.level", local.GetPassiveStacks(id) + 1, passive.maxStacks);
        }

        private void Choose(int slot)
        {
            PlayerProgression local = PlayerProgression.FindLocal();
            if (local == null)
                return;

            int offer = OfferKey(local);
            if (offer == _chosenOffer)
                return;

            _chosenOffer = offer;
            _chosenSlot = slot;
            _chosenAt = Time.unscaledTime;
            StartFlyer(_cards[slot], local.GetOfferedPassive(slot));
            local.RequestChoosePassive(slot);
        }

        /// <summary>
        /// The picked card's icon flies to its spot in the HUD row of picked passives (MatchStatsPanel), arcing up
        /// and shrinking on the way, then that slot pops. Lives on the canvas itself, so it outlives the cards.
        /// </summary>
        private void StartFlyer(Card card, int passiveId)
        {
            if (_flyer != null && _flyer.Image != null)
                Destroy(_flyer.Image.gameObject);

            MatchStatsPanel stats = MatchStatsPanel.Instance;
            if (card.Icon.sprite == null || stats == null)
            {
                _flyer = null;
                return;
            }

            var image = new GameObject("FlyingPassive", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(transform, false);
            image.sprite = card.Icon.sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = card.Icon.rectTransform.rect.size;
            image.rectTransform.position = card.Icon.rectTransform.position;
            _flyer = new Flyer
            {
                Image = image,
                PassiveId = passiveId,
                Start = card.Icon.rectTransform.position,
                StartSize = card.Icon.rectTransform.rect.size.x,
                StartedAt = Time.unscaledTime
            };
        }

        private void Update()
        {
            if (_flyer == null || _flyer.Image == null)
                return;

            MatchStatsPanel stats = MatchStatsPanel.Instance;
            float t = Mathf.Clamp01((Time.unscaledTime - _flyer.StartedAt) / FlySeconds);
            if (stats == null || t >= 1f)
            {
                stats?.PopPassive(_flyer.PassiveId);
                Destroy(_flyer.Image.gameObject);
                _flyer = null;
                return;
            }

            // Quadratic Bezier with the control point above the midpoint: a short hop up, then a dive into the slot.
            Vector3 end = stats.GetSlotPosition(_flyer.PassiveId);
            Vector3 control = (_flyer.Start + end) * 0.5f + new Vector3(0f, Mathf.Abs(end.x - _flyer.Start.x) * 0.35f + 120f, 0f);
            float ease = 1f - (1f - t) * (1f - t) * (1f - t);
            float u = 1f - ease;
            _flyer.Image.rectTransform.position = u * u * _flyer.Start + 2f * u * ease * control + ease * ease * end;
            float size = Mathf.Lerp(_flyer.StartSize, stats.SlotSize, ease) * (1f + 0.25f * Mathf.Sin(t * Mathf.PI));
            _flyer.Image.rectTransform.sizeDelta = new Vector2(size, size);
            _flyer.Image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 360f * ease);
        }

        private static int OfferKey(PlayerProgression local)
        {
            return (local.GetOfferedPassive(0) + 1) | (local.GetOfferedPassive(1) + 1) << 8
                | (local.GetOfferedPassive(2) + 1) << 16 | local.PassivePicks << 24;
        }

        private sealed class Flyer
        {
            public Image Image;
            public int PassiveId;
            public Vector3 Start;
            public float StartSize;
            public float StartedAt;
        }

        private sealed class Card
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public Image Border;
            public Image Shine;
            public Vector2 Home;
            public Image Icon;
            public Text Name;
            public Text Stacks;
            public Text Description;
        }
    }
}
