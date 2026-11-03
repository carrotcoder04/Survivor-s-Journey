using System.Collections.Generic;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Red warning disc under an elite or boss while it winds up a strike: a faint circle the size of its reach and a
    /// brighter disc filling it as the windup runs out, so players can step away in time. Presentation only, pooled.
    /// </summary>
    public sealed class AttackTelegraph : MonoBehaviour
    {
        private const int TextureSize = 64;
        private const int SortingOrder = DepthSort.GroundOrder;

        private static AttackTelegraph _instance;
        private static Sprite _disc;

        private readonly List<Warning> _active = new List<Warning>();
        private readonly Stack<Warning> _pool = new Stack<Warning>();

        public static void Show(Transform follow, float radius, float seconds, Color color)
        {
            if (follow == null || radius <= 0f)
                return;

            if (_instance == null)
                _instance = new GameObject("AttackTelegraphs").AddComponent<AttackTelegraph>();
            _instance.Spawn(follow, radius, Mathf.Max(0.05f, seconds), color);
        }

        private void Spawn(Transform follow, float radius, float seconds, Color color)
        {
            Warning warning = _pool.Count > 0 ? _pool.Pop() : Create();
            warning.Follow = follow;
            warning.Radius = radius;
            warning.StartTime = Time.time;
            warning.Duration = seconds;
            warning.Color = color;
            warning.Outer.gameObject.SetActive(true);
            warning.Inner.gameObject.SetActive(true);
            _active.Add(warning);
            Place(warning, 0f);
        }

        private Warning Create()
        {
            if (_disc == null)
                _disc = CreateDisc();

            return new Warning { Outer = CreatePart("Range", SortingOrder), Inner = CreatePart("Fill", SortingOrder + 1) };
        }

        private SpriteRenderer CreatePart(string name, int order)
        {
            var part = new GameObject(name).AddComponent<SpriteRenderer>();
            part.transform.SetParent(transform, false);
            part.sprite = _disc;
            part.sortingOrder = order;
            return part;
        }

        private void LateUpdate()
        {
            for (int index = _active.Count - 1; index >= 0; index--)
            {
                Warning warning = _active[index];
                float t = (Time.time - warning.StartTime) / warning.Duration;
                if (t >= 1f || warning.Follow == null || !warning.Follow.gameObject.activeInHierarchy)
                {
                    warning.Outer.gameObject.SetActive(false);
                    warning.Inner.gameObject.SetActive(false);
                    _active.RemoveAt(index);
                    _pool.Push(warning);
                    continue;
                }

                Place(warning, t);
            }
        }

        private static void Place(Warning warning, float t)
        {
            Vector3 position = warning.Follow.position;
            float diameter = warning.Radius * 2f;
            warning.Outer.transform.position = position;
            warning.Outer.transform.localScale = Vector3.one * diameter;
            warning.Outer.color = new Color(warning.Color.r, warning.Color.g, warning.Color.b, 0.22f);
            warning.Inner.transform.position = position;
            warning.Inner.transform.localScale = Vector3.one * diameter * Mathf.Lerp(0.15f, 1f, t);
            warning.Inner.color = new Color(warning.Color.r, warning.Color.g, warning.Color.b, Mathf.Lerp(0.25f, 0.55f, t));
        }

        /// <summary>Soft-edged white disc, 1 world unit across.</summary>
        private static Sprite CreateDisc()
        {
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float center = (TextureSize - 1) * 0.5f;
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    float distance = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center)) / center;
                    float alpha = Mathf.Clamp01((1f - distance) * 8f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, TextureSize, TextureSize), new Vector2(0.5f, 0.5f), TextureSize);
        }

        private sealed class Warning
        {
            public SpriteRenderer Outer;
            public SpriteRenderer Inner;
            public Transform Follow;
            public float Radius;
            public float StartTime;
            public float Duration;
            public Color Color;
        }
    }
}
