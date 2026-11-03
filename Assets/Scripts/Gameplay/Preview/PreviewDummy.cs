using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Gameplay.Preview
{
    /// <summary>
    /// SkillPreview training dummy, tuned on the reference video (Assets/_CLone): on each hit the whole body turns
    /// deep red for a moment, a thin red HP bar shows under the feet and a white "-N" (black outline) pops big on the
    /// body, shrinks, drifts up a little, then fades in place. Never dies: HP refills after a short pause.
    /// </summary>
    public sealed class PreviewDummy : MonoBehaviour
    {
        public static readonly List<PreviewDummy> All = new List<PreviewDummy>();

        private static readonly Color FlashColor = new Color(1f, 0.15f, 0.15f, 1f);
        private const float FlashSeconds = 0.25f;

        private static readonly Color BarFillColor = new Color(0.86f, 0.18f, 0.18f, 1f);
        private static readonly Color BarBackColor = new Color(0.12f, 0.05f, 0.05f, 0.85f);
        private const float BarHeight = 0.014f;
        private const float BarGap = 0.01f;
        private const float MaxHp = 1000f;
        private const float RefillDelay = 2f;

        private const float PopupStartScale = 1.6f;
        private const float PopupShrinkSeconds = 0.15f;
        private const float PopupRise = 0.06f;
        private const float PopupRiseSeconds = 0.35f;
        private const float PopupHoldSeconds = 0.55f;
        private const float PopupFadeSeconds = 0.3f;
        private const float PopupJitterX = 0.08f;
        /// <summary>Height of the number on the body, 0 = feet, 1 = head.</summary>
        private const float PopupBodyHeight = 0.36f;

        private static Sprite _pixel;

        private SpriteRenderer[] _body;
        private Color[] _bodyColors;
        private float _flashUntil = -1f;

        private Bounds _bounds;
        private int _sortingLayer;
        private int _sortingOrder;
        private Transform _barFill;
        private GameObject _bar;
        private float _barWidth;
        private float _hp = MaxHp;
        private float _lastHitTime;

        private float _popupSize = 1f;
        private float _hitRadius = 0.08f;

        /// <summary>Extra reach added to every hit test (body size; the server tests colliders, not points).</summary>
        public float HitRadius => _hitRadius;
        public Vector2 Position => transform.position;

        public void Setup(float hitRadius, float popupSize)
        {
            _hitRadius = Mathf.Max(0f, hitRadius);
            _popupSize = Mathf.Max(0.1f, popupSize);
        }

        private void Awake()
        {
            _body = GetComponentsInChildren<SpriteRenderer>(true);
            _bodyColors = new Color[_body.Length];
            SpriteRenderer main = _body.Length > 0 ? _body[0] : null;
            _bounds = main != null && main.sprite != null ? main.bounds : new Bounds(transform.position, new Vector3(0.3f, 0.38f, 0f));
            _sortingLayer = main != null ? main.sortingLayerID : 0;
            _sortingOrder = main != null ? main.sortingOrder : 0;
            BuildBar();
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void LateUpdate()
        {
            if (_flashUntil >= 0f && Time.time >= _flashUntil)
                EndFlash();

            if (_hp < MaxHp && Time.time - _lastHitTime >= RefillDelay)
                SetHp(MaxHp);
        }

        public void TakeHit(float damage)
        {
            int amount = Mathf.Max(1, Mathf.RoundToInt(damage));
            _lastHitTime = Time.time;
            _bar.SetActive(true);
            SetHp(_hp - amount <= 0f ? MaxHp : _hp - amount);
            StartFlash();
            StartCoroutine(Popup(amount));
        }

        private void StartFlash()
        {
            if (_flashUntil < 0f)
            {
                for (int index = 0; index < _body.Length; index++)
                {
                    _bodyColors[index] = _body[index].color;
                    _body[index].color = _bodyColors[index] * FlashColor;
                }
            }

            _flashUntil = Time.time + FlashSeconds;
        }

        private void EndFlash()
        {
            _flashUntil = -1f;
            for (int index = 0; index < _body.Length; index++)
                _body[index].color = _bodyColors[index];
        }

        /// <summary>Thin bar just under the feet, as wide as the body without the arms; hidden until the first hit.</summary>
        private void BuildBar()
        {
            _barWidth = _bounds.size.x * 0.65f;
            _bar = new GameObject("HpBar");
            _bar.transform.SetParent(transform, false);
            _bar.transform.position = new Vector3(_bounds.center.x, _bounds.min.y - BarGap - BarHeight * 0.5f, transform.position.z);

            CreateQuad("Back", _bar.transform, BarBackColor, _sortingOrder + 1).localScale = new Vector3(_barWidth, BarHeight, 1f);

            // The fill shrinks toward the left edge.
            var pivot = new GameObject("FillPivot").transform;
            pivot.SetParent(_bar.transform, false);
            pivot.localPosition = new Vector3(-_barWidth * 0.5f, 0f, 0f);
            Transform fill = CreateQuad("Fill", pivot, BarFillColor, _sortingOrder + 2);
            fill.localPosition = new Vector3(_barWidth * 0.5f, 0f, 0f);
            fill.localScale = new Vector3(_barWidth, BarHeight, 1f);
            _barFill = pivot;
            _bar.SetActive(false);
        }

        private Transform CreateQuad(string name, Transform parent, Color color, int order)
        {
            var quad = new GameObject(name);
            quad.transform.SetParent(parent, false);
            var renderer = quad.AddComponent<SpriteRenderer>();
            renderer.sprite = Pixel();
            renderer.color = color;
            renderer.sortingLayerID = _sortingLayer;
            renderer.sortingOrder = order;
            return quad.transform;
        }

        private void SetHp(float hp)
        {
            _hp = Mathf.Clamp(hp, 0f, MaxHp);
            _barFill.localScale = new Vector3(_hp / MaxHp, 1f, 1f);
        }

        private IEnumerator Popup(int amount)
        {
            var popup = new GameObject("DamagePopup");
            Vector3 start = new Vector3(
                _bounds.center.x + Random.Range(-PopupJitterX, PopupJitterX),
                Mathf.Lerp(_bounds.min.y, _bounds.max.y, PopupBodyHeight),
                transform.position.z);
            popup.transform.position = start;

            var text = popup.AddComponent<TextMeshPro>();
            text.text = "-" + amount;
            text.fontSize = _popupSize;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.color = Color.white;
            text.outlineWidth = 0.3f;
            text.outlineColor = new Color32(20, 12, 12, 255);
            text.sortingLayerID = _sortingLayer;
            text.sortingOrder = _sortingOrder + 100;

            float total = PopupHoldSeconds + PopupFadeSeconds;
            for (float time = 0f; time < total; time += Time.deltaTime)
            {
                // Big pop that settles quickly, a short ease-out rise, then a fade where it stands.
                float shrink = Mathf.Clamp01(time / PopupShrinkSeconds);
                float scale = Mathf.Lerp(PopupStartScale, 1f, 1f - (1f - shrink) * (1f - shrink));
                float rise = 1f - Mathf.Pow(1f - Mathf.Clamp01(time / PopupRiseSeconds), 3f);
                popup.transform.localScale = Vector3.one * scale;
                popup.transform.position = start + new Vector3(0f, PopupRise * rise, 0f);
                text.alpha = time < PopupHoldSeconds ? 1f : 1f - (time - PopupHoldSeconds) / PopupFadeSeconds;
                yield return null;
            }

            Destroy(popup);
        }

        /// <summary>Body reach added to every hit test.</summary>
        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 1f, 1f, 0.5f);
            PreviewSkillHits.DrawCircle(Position, _hitRadius);
        }

        private static Sprite Pixel()
        {
            if (_pixel == null)
                _pixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
            return _pixel;
        }
    }
}
