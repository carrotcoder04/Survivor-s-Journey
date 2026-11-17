using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Procedural UI effects for the Home screens (opening chests, upgrading, fusing): a glow, light rays, a ring and
    /// sparks drawn once into small textures, animated on a layer above everything on the root canvas.
    /// Presentation only, unscaled time, nothing blocks input except the chest sequence (tap to skip).
    /// </summary>
    public static class UiFx
    {
        private static Sprite _glow;
        private static Sprite _rays;
        private static Sprite _ring;
        private static Sprite _spark;

        /// <summary>Soft round light, bright in the middle.</summary>
        public static Sprite Glow => _glow != null ? _glow : _glow = Draw(64, (x, y) =>
        {
            float d = Mathf.Clamp01(Mathf.Sqrt(x * x + y * y));
            return (1f - d) * (1f - d);
        });

        /// <summary>Twelve soft light rays from the centre.</summary>
        public static Sprite Rays => _rays != null ? _rays : _rays = Draw(128, (x, y) =>
        {
            float d = Mathf.Sqrt(x * x + y * y);
            if (d > 1f)
                return 0f;
            float beam = Mathf.Pow(Mathf.Abs(Mathf.Cos(Mathf.Atan2(y, x) * 6f)), 12f);
            return beam * (1f - d) * Mathf.Clamp01(d * 4f);
        });

        /// <summary>A thin bright ring (shock wave).</summary>
        public static Sprite Ring => _ring != null ? _ring : _ring = Draw(128, (x, y) =>
        {
            float d = Mathf.Sqrt(x * x + y * y);
            float band = (d - 0.85f) / 0.08f;
            return Mathf.Exp(-band * band);
        });

        /// <summary>A four-pointed twinkle.</summary>
        public static Sprite Spark => _spark != null ? _spark : _spark = Draw(32, (x, y) =>
        {
            float ax = Mathf.Abs(x);
            float ay = Mathf.Abs(y);
            float cross = Mathf.Clamp01(1f - ax * ay * 18f - (ax + ay) * 0.6f);
            float core = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 2.2f);
            return Mathf.Max(cross * cross, core);
        });

        /// <summary>A light burst on <paramref name="target"/>: flash, ring, turning rays and sparks flying out.</summary>
        public static void Burst(RectTransform target, Color color, float scale = 1f)
        {
            RectTransform layer = Layer(target);
            if (layer != null)
                Run(layer, BurstRoutine(layer, Center(layer, target), color, scale));
        }

        /// <summary>Shakes <paramref name="target"/> around its current position, then puts it back.</summary>
        public static void Shake(RectTransform target, float seconds = 0.4f, float strength = 12f)
        {
            RectTransform layer = Layer(target);
            if (layer != null)
                Run(layer, ShakeRoutine(target, seconds, strength));
        }

        /// <summary>Scales <paramref name="target"/> up and back (a "pop").</summary>
        public static void Punch(RectTransform target, float amount = 0.35f, float seconds = 0.35f)
        {
            RectTransform layer = Layer(target);
            if (layer != null)
                Run(layer, PunchRoutine(target, amount, seconds));
        }

        /// <summary>A short red flash and shake: something failed.</summary>
        public static void Fail(RectTransform target)
        {
            RectTransform layer = Layer(target);
            if (layer == null)
                return;

            Image flash = Add(layer, Glow, new Color(1f, 0.15f, 0.1f, 0.9f), Center(layer, target), Size(target) * 2f);
            Run(layer, FadeRoutine(flash, 0.5f, 1.2f));
            Shake(target, 0.45f, 14f);
        }

        /// <summary>Text that rises from <paramref name="target"/> and fades ("+5", "Thất bại").</summary>
        public static void FloatText(RectTransform target, string text, Color color, Font font, int size = 46)
        {
            RectTransform layer = Layer(target);
            if (layer == null)
                return;

            var label = new GameObject("FxText", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.rectTransform.SetParent(layer, false);
            label.rectTransform.sizeDelta = new Vector2(600f, 80f);
            label.rectTransform.anchoredPosition = Center(layer, target);
            label.font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = size;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = color;
            label.text = text;
            label.raycastTarget = false;
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(2f, -2f);
            Run(layer, FloatRoutine(label));
        }

        /// <summary>
        /// Opening a chest: the chest jumps to the middle of the screen, shakes harder and harder in a growing glow,
        /// then bursts open. <paramref name="opened"/> runs at the burst (show the rewards there). Tap to skip ahead.
        /// </summary>
        public static void OpenChest(RectTransform anywhere, Sprite chest, Color color, Action opened)
        {
            RectTransform layer = Layer(anywhere);
            if (layer == null)
            {
                opened?.Invoke();
                return;
            }

            Run(layer, ChestRoutine(layer, chest, color, opened));
        }

        /// <summary>
        /// Fusing: copies of <paramref name="icons"/> fly from their slots to the middle of them and merge in a flash.
        /// Success shows <paramref name="result"/> popping out with rays; failure is a red burst.
        /// </summary>
        public static void Fuse(IReadOnlyList<(RectTransform Rect, Sprite Sprite)> icons, bool success, Sprite result, Color color, Action merged = null)
        {
            if (icons == null || icons.Count == 0)
                return;

            RectTransform layer = Layer(icons[0].Rect);
            if (layer != null)
                Run(layer, FuseRoutine(layer, icons, success, result, color, merged));
        }

        /// <summary>The effect layer of <paramref name="anywhere"/>'s root canvas, drawn above everything else.</summary>
        public static RectTransform Layer(Transform anywhere)
        {
            Canvas canvas = anywhere != null ? anywhere.GetComponentInParent<Canvas>() : null;
            if (canvas == null)
                return null;

            Transform root = canvas.rootCanvas.transform;
            var layer = root.Find("UiFxLayer") as RectTransform;
            if (layer == null)
            {
                layer = new GameObject("UiFxLayer", typeof(RectTransform), typeof(FxRunner)).GetComponent<RectTransform>();
                layer.SetParent(root, false);
                layer.anchorMin = Vector2.zero;
                layer.anchorMax = Vector2.one;
                layer.offsetMin = Vector2.zero;
                layer.offsetMax = Vector2.zero;
            }

            layer.SetAsLastSibling();
            return layer;
        }

        public static Image Add(RectTransform parent, Sprite sprite, Color color, Vector2 position, float size)
        {
            var image = new GameObject("Fx", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.anchoredPosition = position;
            image.rectTransform.sizeDelta = new Vector2(size, size);
            image.sprite = sprite;
            image.color = color;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Centre of <paramref name="target"/> in the layer's coordinates (layer is centred on the canvas).</summary>
        private static Vector2 Center(RectTransform layer, RectTransform target)
        {
            Vector3 world = target.TransformPoint(target.rect.center);
            return layer.InverseTransformPoint(world);
        }

        private static float Size(RectTransform target)
        {
            Vector2 size = target.rect.size;
            return Mathf.Max(40f, Mathf.Min(size.x, size.y));
        }

        private static void Run(RectTransform layer, IEnumerator routine)
        {
            layer.GetComponent<FxRunner>().StartCoroutine(routine);
        }

        private static IEnumerator BurstRoutine(RectTransform layer, Vector2 position, Color color, float scale)
        {
            Image flash = Add(layer, Glow, Color.Lerp(color, Color.white, 0.6f), position, 220f * scale);
            Image rays = Add(layer, Rays, color, position, 320f * scale);
            Image ring = Add(layer, Ring, color, position, 60f * scale);
            var sparks = new List<(Image Image, Vector2 Velocity, float Spin)>();
            for (int index = 0; index < 16; index++)
            {
                float angle = UnityEngine.Random.value * Mathf.PI * 2f;
                float speed = UnityEngine.Random.Range(260f, 620f) * scale;
                Image spark = Add(layer, Spark, Color.Lerp(color, Color.white, UnityEngine.Random.value * 0.6f), position,
                    UnityEngine.Random.Range(18f, 34f) * scale);
                sparks.Add((spark, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed, UnityEngine.Random.Range(-360f, 360f)));
            }

            const float duration = 0.75f;
            for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
            {
                float k = time / duration;
                SetAlpha(flash, Mathf.Clamp01(1f - k * 2.5f));
                flash.rectTransform.localScale = Vector3.one * (0.6f + k * 1.2f);
                SetAlpha(rays, (1f - k) * 0.9f);
                rays.rectTransform.localScale = Vector3.one * (0.5f + k * 0.8f);
                rays.rectTransform.localRotation = Quaternion.Euler(0f, 0f, time * 90f);
                SetAlpha(ring, 1f - k);
                ring.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(60f, 460f, 1f - (1f - k) * (1f - k)) * scale;
                float drag = Mathf.Pow(0.05f, Time.unscaledDeltaTime);
                for (int index = 0; index < sparks.Count; index++)
                {
                    (Image spark, Vector2 velocity, float spin) = sparks[index];
                    spark.rectTransform.anchoredPosition += velocity * Time.unscaledDeltaTime;
                    spark.rectTransform.localRotation = Quaternion.Euler(0f, 0f, time * spin);
                    SetAlpha(spark, 1f - k);
                    sparks[index] = (spark, velocity * drag, spin);
                }

                yield return null;
            }

            Destroy(flash, rays, ring);
            foreach ((Image spark, _, _) in sparks)
                Destroy(spark);
        }

        private static IEnumerator ShakeRoutine(RectTransform target, float seconds, float strength)
        {
            Vector2 home = target.anchoredPosition;
            for (float time = 0f; time < seconds && target != null; time += Time.unscaledDeltaTime)
            {
                float fade = 1f - time / seconds;
                target.anchoredPosition = home + UnityEngine.Random.insideUnitCircle * strength * fade;
                yield return null;
            }

            if (target != null)
                target.anchoredPosition = home;
        }

        private static IEnumerator PunchRoutine(RectTransform target, float amount, float seconds)
        {
            for (float time = 0f; time < seconds && target != null; time += Time.unscaledDeltaTime)
            {
                float k = time / seconds;
                target.localScale = Vector3.one * (1f + Mathf.Sin(k * Mathf.PI) * amount);
                yield return null;
            }

            if (target != null)
                target.localScale = Vector3.one;
        }

        private static IEnumerator FadeRoutine(Image image, float seconds, float grow)
        {
            float start = image.color.a;
            for (float time = 0f; time < seconds; time += Time.unscaledDeltaTime)
            {
                float k = time / seconds;
                SetAlpha(image, start * (1f - k));
                image.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, grow, k);
                yield return null;
            }

            Destroy(image);
        }

        private static IEnumerator FloatRoutine(Text label)
        {
            Vector2 start = label.rectTransform.anchoredPosition;
            Color color = label.color;
            const float duration = 1.1f;
            for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
            {
                float k = time / duration;
                label.rectTransform.anchoredPosition = start + new Vector2(0f, 40f + 90f * k);
                label.rectTransform.localScale = Vector3.one * (k < 0.15f ? Mathf.Lerp(0.5f, 1.15f, k / 0.15f) : Mathf.Lerp(1.15f, 1f, (k - 0.15f) * 4f));
                color.a = k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f;
                label.color = color;
                yield return null;
            }

            UnityEngine.Object.Destroy(label.gameObject);
        }

        private static IEnumerator ChestRoutine(RectTransform layer, Sprite chestSprite, Color color, Action opened)
        {
            var dim = new GameObject("FxDim", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Image>();
            dim.rectTransform.SetParent(layer, false);
            dim.rectTransform.anchorMin = Vector2.zero;
            dim.rectTransform.anchorMax = Vector2.one;
            dim.rectTransform.offsetMin = Vector2.zero;
            dim.rectTransform.offsetMax = Vector2.zero;
            dim.color = new Color(0f, 0f, 0f, 0f);
            bool skip = false;
            dim.GetComponent<Button>().onClick.AddListener(() => skip = true);

            Image glow = Add(layer, Glow, new Color(color.r, color.g, color.b, 0f), Vector2.zero, 200f);
            Image rays = Add(layer, Rays, new Color(color.r, color.g, color.b, 0f), Vector2.zero, 420f);
            Image chest = Add(layer, chestSprite, Color.white, Vector2.zero, 220f);
            chest.enabled = chestSprite != null;
            chest.rectTransform.localScale = Vector3.zero;

            // Pop in.
            const float popIn = 0.35f;
            for (float time = 0f; time < popIn && !skip; time += Time.unscaledDeltaTime)
            {
                float k = time / popIn;
                SetAlpha(dim, 0.75f * k);
                chest.rectTransform.localScale = Vector3.one * EaseOutBack(k);
                yield return null;
            }

            // Shake harder and harder while the light grows.
            const float charge = 1.1f;
            float nextSpark = 0f;
            for (float time = 0f; time < charge && !skip; time += Time.unscaledDeltaTime)
            {
                float k = time / charge;
                SetAlpha(dim, 0.75f);
                chest.rectTransform.localScale = Vector3.one * (1f + k * 0.15f);
                chest.rectTransform.anchoredPosition = UnityEngine.Random.insideUnitCircle * (2f + k * 14f);
                chest.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(time * 45f) * (2f + k * 9f));
                glow.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(200f, 520f, k);
                SetAlpha(glow, Mathf.Lerp(0.2f, 0.95f, k));
                SetAlpha(rays, k * 0.7f);
                rays.rectTransform.localRotation = Quaternion.Euler(0f, 0f, time * 60f);
                if (time >= nextSpark)
                {
                    nextSpark = time + Mathf.Lerp(0.25f, 0.06f, k);
                    Image spark = Add(layer, Spark, Color.Lerp(color, Color.white, 0.5f),
                        UnityEngine.Random.insideUnitCircle * 140f, UnityEngine.Random.Range(16f, 30f));
                    Run(layer, FadeRoutine(spark, 0.5f, 1.6f));
                }

                yield return null;
            }

            // Burst: rewards appear under a white flash.
            Destroy(chest, glow);
            opened?.Invoke();
            layer.SetAsLastSibling();
            Image flash = Add(layer, Glow, Color.white, Vector2.zero, 1400f);
            Run(layer, BurstRoutine(layer, Vector2.zero, color, 1.8f));
            const float burst = 0.45f;
            for (float time = 0f; time < burst; time += Time.unscaledDeltaTime)
            {
                float k = time / burst;
                SetAlpha(flash, 1f - k);
                SetAlpha(dim, 0.75f * (1f - k));
                SetAlpha(rays, 0.7f * (1f - k));
                rays.rectTransform.localScale = Vector3.one * (1f + k);
                yield return null;
            }

            Destroy(flash, rays, dim);
        }

        private static IEnumerator FuseRoutine(RectTransform layer, IReadOnlyList<(RectTransform Rect, Sprite Sprite)> icons, bool success, Sprite result,
            Color color, Action merged)
        {
            var copies = new List<(Image Image, Vector2 From)>();
            Vector2 center = Vector2.zero;
            foreach ((RectTransform rect, Sprite sprite) in icons)
            {
                Vector2 from = Center(layer, rect);
                center += from;
                Image copy = Add(layer, sprite, Color.white, from, Size(rect));
                copies.Add((copy, from));
            }

            center /= icons.Count;
            Image glow = Add(layer, Glow, new Color(color.r, color.g, color.b, 0f), center, 260f);

            // Gather: spin inward faster and faster.
            const float gather = 0.55f;
            for (float time = 0f; time < gather; time += Time.unscaledDeltaTime)
            {
                float k = time / gather;
                float eased = k * k * k;
                foreach ((Image copy, Vector2 from) in copies)
                {
                    Vector2 offset = from - center;
                    float angle = eased * 220f * Mathf.Deg2Rad;
                    Vector2 turned = new Vector2(
                        offset.x * Mathf.Cos(angle) - offset.y * Mathf.Sin(angle),
                        offset.x * Mathf.Sin(angle) + offset.y * Mathf.Cos(angle));
                    copy.rectTransform.anchoredPosition = center + turned * (1f - eased);
                    copy.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 0.4f, eased);
                    copy.rectTransform.localRotation = Quaternion.Euler(0f, 0f, eased * 360f);
                }

                SetAlpha(glow, k * 0.9f);
                yield return null;
            }

            foreach ((Image copy, _) in copies)
                Destroy(copy);
            merged?.Invoke();
            Run(layer, FadeRoutine(glow, 0.4f, 2f));
            if (!success)
            {
                Run(layer, BurstRoutine(layer, center, new Color(1f, 0.2f, 0.15f), 1.1f));
                yield break;
            }

            Run(layer, BurstRoutine(layer, center, color, 1.5f));
            Image rays = Add(layer, Rays, color, center, 380f);
            Image item = Add(layer, result, Color.white, center, 150f);
            item.enabled = result != null;
            const float show = 1.6f;
            for (float time = 0f; time < show; time += Time.unscaledDeltaTime)
            {
                float k = time / show;
                float alpha = k < 0.8f ? 1f : 1f - (k - 0.8f) / 0.2f;
                item.rectTransform.localScale = Vector3.one * (k < 0.2f ? EaseOutBack(k / 0.2f) : 1f);
                SetAlpha(item, alpha);
                rays.rectTransform.localRotation = Quaternion.Euler(0f, 0f, time * 70f);
                SetAlpha(rays, 0.85f * alpha);
                yield return null;
            }

            Destroy(item, rays);
        }

        private static float EaseOutBack(float t)
        {
            const float overshoot = 1.70158f;
            float x = t - 1f;
            return 1f + x * x * ((overshoot + 1f) * x + overshoot);
        }

        private static void SetAlpha(Graphic graphic, float alpha)
        {
            Color color = graphic.color;
            color.a = alpha;
            graphic.color = color;
        }

        private static void Destroy(params Graphic[] graphics)
        {
            foreach (Graphic graphic in graphics)
            {
                if (graphic != null)
                    UnityEngine.Object.Destroy(graphic.gameObject);
            }
        }

        /// <summary>White texture of <paramref name="size"/>² whose alpha is <paramref name="alpha"/>(x, y), x and y in [-1, 1].</summary>
        private static Sprite Draw(int size, Func<float, float, float> alpha)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(u, v)));
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>Runs the effect coroutines on the layer (lives as long as the canvas).</summary>
        private sealed class FxRunner : MonoBehaviour
        {
        }
    }

    /// <summary>
    /// Light behind the icon of an upgraded item (+N): green, blue, purple, then gold as the level rises; turning rays
    /// from +7 and twinkles at +10. Sits behind the icon as a sibling (ignored by layouts) and follows it every frame.
    /// </summary>
    public sealed class UpgradeGlow : MonoBehaviour
    {
        private RectTransform _target;
        private Graphic _targetGraphic;
        private Image _glow;
        private Image _rays;
        private Image _twinkle;
        private int _level;

        /// <summary>Shows the glow for <paramref name="level"/> behind <paramref name="icon"/>; 0 hides it.</summary>
        public static void Apply(Image icon, int level)
        {
            if (icon == null)
                return;

            Transform parent = icon.transform.parent;
            string name = icon.name + "Glow";
            var existing = parent != null ? parent.Find(name) : null;
            UpgradeGlow glow = existing != null ? existing.GetComponent<UpgradeGlow>() : null;
            if (level <= 0)
            {
                if (glow != null)
                    glow.gameObject.SetActive(false);
                return;
            }

            if (glow == null)
            {
                glow = Create(icon, name);
                // The light stays inside the slot: it must not spill over the neighbouring slots, which would be drawn
                // over or under it depending on their order in the grid.
                if (parent.TryGetComponent(out Image slotBackground) && !parent.TryGetComponent(out RectMask2D _))
                    parent.gameObject.AddComponent<RectMask2D>();
            }
            glow._level = level;
            Color color = LevelColor(level);
            glow._glow.color = color;
            glow._rays.color = color;
            glow._rays.gameObject.SetActive(level >= 7);
            glow._twinkle.gameObject.SetActive(level >= 10);
            glow.gameObject.SetActive(true);
            glow.transform.SetSiblingIndex(icon.transform.GetSiblingIndex());
        }

        public static Color LevelColor(int level)
        {
            if (level >= 10)
                return new Color(1f, 0.8f, 0.25f);
            if (level >= 7)
                return new Color(0.8f, 0.45f, 1f);
            if (level >= 4)
                return new Color(0.35f, 0.7f, 1f);
            return new Color(0.4f, 1f, 0.5f);
        }

        private static UpgradeGlow Create(Image icon, string name)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(LayoutElement)).GetComponent<RectTransform>();
            root.SetParent(icon.transform.parent, false);
            root.GetComponent<LayoutElement>().ignoreLayout = true;
            var glow = root.gameObject.AddComponent<UpgradeGlow>();
            glow._target = icon.rectTransform;
            glow._targetGraphic = icon;
            glow._rays = Child(root, UiFx.Rays, 1.15f);
            glow._glow = Child(root, UiFx.Glow, 1f);
            glow._twinkle = Child(root, UiFx.Spark, 0.3f);
            return glow;
        }

        private static Image Child(RectTransform parent, Sprite sprite, float size)
        {
            var image = new GameObject("Fx", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.anchorMin = new Vector2(0.5f - size * 0.5f, 0.5f - size * 0.5f);
            image.rectTransform.anchorMax = new Vector2(0.5f + size * 0.5f, 0.5f + size * 0.5f);
            image.rectTransform.offsetMin = Vector2.zero;
            image.rectTransform.offsetMax = Vector2.zero;
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        private void LateUpdate()
        {
            bool visible = _target != null && _targetGraphic.isActiveAndEnabled;
            _glow.enabled = visible;
            _rays.enabled = visible;
            _twinkle.enabled = visible;
            if (!visible)
                return;

            var rect = (RectTransform)transform;
            rect.position = _target.TransformPoint(_target.rect.center);
            float size = Mathf.Min(_target.rect.width, _target.rect.height) * 1.2f;
            rect.sizeDelta = new Vector2(size, size);

            float time = Time.unscaledTime;
            float strength = Mathf.Lerp(0.45f, 0.85f, Mathf.Clamp01(_level / 10f));
            Color color = _glow.color;
            color.a = strength * (0.75f + 0.25f * Mathf.Sin(time * 3f));
            _glow.color = color;
            if (_rays.gameObject.activeSelf)
            {
                _rays.rectTransform.localRotation = Quaternion.Euler(0f, 0f, time * 30f);
                color.a = 0.5f + 0.2f * Mathf.Sin(time * 2f);
                _rays.color = color;
            }

            if (_twinkle.gameObject.activeSelf)
            {
                // A twinkle hops around the icon edge every second.
                float phase = time % 1f;
                float spot = Mathf.Floor(time) * 2.399f;
                _twinkle.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(spot), Mathf.Sin(spot)) * size * 0.3f;
                _twinkle.rectTransform.localScale = Vector3.one * Mathf.Sin(phase * Mathf.PI);
                _twinkle.color = Color.white;
            }
        }
    }
}
