using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Floating damage numbers: pop up above the body, jump a little sideways, rise and fade. Pooled world-space
    /// TextMeshPro objects shared by every character (presentation only).
    /// </summary>
    public sealed class DamageNumbers : MonoBehaviour
    {
        private const float Lifetime = 0.75f;
        private const float TextLifetime = 1.5f;
        private const float RiseDistance = 0.28f;
        private const float StartScale = 1.6f;
        private const float FontSize = 1.1f;
        private const int SortingOrder = DepthSort.DamageNumberOrder;

        private static DamageNumbers _instance;

        private readonly List<Popup> _active = new List<Popup>();
        private readonly Stack<TextMeshPro> _pool = new Stack<TextMeshPro>();

        /// <summary>Shows <paramref name="amount"/> at <paramref name="position"/>; big hits get a bigger number.</summary>
        public static void Show(Vector3 position, float amount, Color color, bool big)
        {
            if (amount < 0.5f)
                return;

            if (_instance == null)
                _instance = new GameObject("DamageNumbers").AddComponent<DamageNumbers>();
            _instance.Spawn(position, amount, color, big);
        }

        /// <summary>Same popup with any text (e.g. a reward: "+15 vàng").</summary>
        public static void ShowText(Vector3 position, string message, Color color, bool big)
        {
            if (string.IsNullOrEmpty(message))
                return;

            if (_instance == null)
                _instance = new GameObject("DamageNumbers").AddComponent<DamageNumbers>();
            _instance.Spawn(position, message, color, big, TextLifetime);
        }

        private void Spawn(Vector3 position, float amount, Color color, bool big)
        {
            Spawn(position, Mathf.RoundToInt(amount).ToString(), color, big, Lifetime);
        }

        private void Spawn(Vector3 position, string message, Color color, bool big, float lifetime)
        {
            TextMeshPro text = _pool.Count > 0 ? _pool.Pop() : Create();
            text.gameObject.SetActive(true);
            text.text = message;
            text.color = color;
            text.fontSize = big ? FontSize * 1.4f : FontSize;
            // A small random sideways drift so numbers from fast hits do not stack on one spot.
            float drift = Random.Range(-0.08f, 0.08f);
            _active.Add(new Popup { Text = text, Start = position, Drift = drift, StartTime = Time.time, Color = color, Lifetime = lifetime });
            Place(_active[_active.Count - 1], 0f);
        }

        private TextMeshPro Create()
        {
            var created = new GameObject("DamageNumber").AddComponent<TextMeshPro>();
            created.transform.SetParent(transform, false);
            created.alignment = TextAlignmentOptions.Center;
            created.fontStyle = FontStyles.Bold;
            created.outlineWidth = 0.25f;
            created.outlineColor = new Color32(0, 0, 0, 255);
            created.enableWordWrapping = false;
            created.rectTransform.sizeDelta = new Vector2(2f, 0.5f);
            created.sortingOrder = SortingOrder;
            return created;
        }

        private void LateUpdate()
        {
            for (int index = _active.Count - 1; index >= 0; index--)
            {
                Popup popup = _active[index];
                float t = (Time.time - popup.StartTime) / popup.Lifetime;
                if (t >= 1f || popup.Text == null)
                {
                    if (popup.Text != null)
                    {
                        popup.Text.gameObject.SetActive(false);
                        _pool.Push(popup.Text);
                    }

                    _active.RemoveAt(index);
                    continue;
                }

                Place(popup, t);
            }
        }

        /// <summary>Punch in (big, then normal size), rise with ease-out, fade out in the last third.</summary>
        private static void Place(Popup popup, float t)
        {
            float rise = 1f - (1f - t) * (1f - t);
            popup.Text.transform.position = popup.Start + new Vector3(popup.Drift * t * 3f, rise * RiseDistance, 0f);
            float punch = t < 0.15f ? Mathf.Lerp(StartScale, 1f, t / 0.15f) : 1f;
            popup.Text.transform.localScale = Vector3.one * punch;
            Color color = popup.Color;
            color.a = t < 0.66f ? 1f : Mathf.Lerp(1f, 0f, (t - 0.66f) / 0.34f);
            popup.Text.color = color;
        }

        private sealed class Popup
        {
            public TextMeshPro Text;
            public Vector3 Start;
            public float Drift;
            public float StartTime;
            public Color Color;
            public float Lifetime;
        }
    }
}
