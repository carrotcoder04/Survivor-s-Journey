using System.Collections.Generic;
using Gameplay.Combat;
using Gameplay.Data;
using Network.Photon;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Warnings at the screen edge about where enemies come from:
    /// - gates (defend-core mode): before a wave and while it still spawns, a pulsing red arrow points at every open gate,
    ///   with the seconds left before the wave;
    /// - enemies off screen: one arrow per direction (8 sectors) with how many are there; bigger and red when an
    ///   elite or boss is among them.
    /// Built at runtime on its own overlay canvas; presentation only.
    /// </summary>
    public sealed class ThreatIndicators : MonoBehaviour
    {
        private const int Sectors = 8;
        private const float EdgeMargin = 70f;
        private static readonly Color GateColor = new Color(1f, 0.25f, 0.2f);
        private static readonly Color EnemyColor = new Color(1f, 0.85f, 0.3f);
        private static readonly Color DangerColor = new Color(1f, 0.2f, 0.15f);

        private static Sprite _arrowSprite;

        private RectTransform _root;
        private Font _font;
        private readonly List<Arrow> _arrows = new List<Arrow>();
        private readonly int[] _sectorCounts = new int[Sectors];
        private readonly bool[] _sectorDanger = new bool[Sectors];
        private readonly List<SpawnGate> _gates = new List<SpawnGate>();
        private int _used;

        /// <summary>Creates the indicators once, styled with <paramref name="font"/> (the HUD's).</summary>
        public static ThreatIndicators Ensure(Font font)
        {
            var existing = FindFirstObjectByType<ThreatIndicators>();
            if (existing != null)
                return existing;

            var canvasObject = new GameObject("ThreatIndicators", typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -10;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f; // Landscape: the height stays 1080 units on every aspect ratio, wider screens get more width.
            var indicators = canvasObject.AddComponent<ThreatIndicators>();
            // Arrows hug the edge of the safe area, not the notch.
            indicators._root = SafeArea.CreateContainer((RectTransform)canvasObject.transform);
            indicators._font = font != null ? font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return indicators;
        }

        private void LateUpdate()
        {
            _used = 0;
            Camera view = Camera.main;
            MatchDirector director = MatchDirector.Active;
            if (view != null && director != null && director.Object != null && director.Object.IsValid)
            {
                ShowGates(view, director);
                ShowOffscreenEnemies(view, director);
            }

            for (int index = _used; index < _arrows.Count; index++)
                _arrows[index].Root.gameObject.SetActive(false);
        }

        private void ShowGates(Camera view, MatchDirector director)
        {
            DefenseCore core = DefenseCore.Current;
            MatchConfig config = MatchDirector.Config;
            if (core == null || config == null || director.ActiveGates == 0)
                return;

            bool beforeWave = director.Phase == MatchPhase.Countdown || director.Phase == MatchPhase.Intermission;
            bool spawning = director.Phase == MatchPhase.WaveActive && director.EnemiesLeftToSpawn > 0;
            if (!beforeWave && !spawning)
                return;

            string label = beforeWave ? $"{Mathf.CeilToInt(director.PhaseSecondsRemaining)}s" : "!";
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 8f);
            SpawnGateRules.GetGates(director.ActiveGates, _gates);
            foreach (SpawnGate gate in _gates)
            {
                Vector2 position = SpawnGateRules.GetGatePosition(gate, core.Position, config.GateDistance);
                Place(view, position, GateColor, label, 1.25f * pulse, true);
            }
        }

        private void ShowOffscreenEnemies(Camera view, MatchDirector director)
        {
            if (director.Phase != MatchPhase.WaveActive)
                return;

            System.Array.Clear(_sectorCounts, 0, Sectors);
            System.Array.Clear(_sectorDanger, 0, Sectors);
            Vector2 center = view.transform.position;
            foreach (EnemyController enemy in EnemyController.All)
            {
                if (enemy == null || !enemy.IsAlive || IsOnScreen(view, enemy.transform.position))
                    continue;

                Vector2 offset = (Vector2)enemy.transform.position - center;
                float angle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
                int sector = Mathf.RoundToInt(Mathf.Repeat(angle, 360f) / (360f / Sectors)) % Sectors;
                _sectorCounts[sector]++;
                EnemyDefinition definition = enemy.Definition;
                if (definition != null && definition.Tier != EnemyTier.Normal)
                    _sectorDanger[sector] = true;
            }

            for (int sector = 0; sector < Sectors; sector++)
            {
                if (_sectorCounts[sector] == 0)
                    continue;

                float angle = sector * (360f / Sectors) * Mathf.Deg2Rad;
                Vector2 far = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 100f;
                bool danger = _sectorDanger[sector];
                Place(view, far, danger ? DangerColor : EnemyColor, _sectorCounts[sector].ToString(), danger ? 1.15f : 0.85f, false);
            }
        }

        private static bool IsOnScreen(Camera view, Vector3 world)
        {
            Vector3 viewport = view.WorldToViewportPoint(world);
            return viewport.x > 0f && viewport.x < 1f && viewport.y > 0f && viewport.y < 1f;
        }

        /// <summary>
        /// An arrow on the screen edge in the direction of <paramref name="world"/>; when the spot is on screen
        /// (a gate close by), the arrow sits on it pointing down instead.
        /// </summary>
        private void Place(Camera view, Vector2 world, Color color, string label, float scale, bool showOnScreen)
        {
            Vector2 size = _root.rect.size;
            Vector3 viewport = view.WorldToViewportPoint(world);
            bool onScreen = viewport.x > 0.05f && viewport.x < 0.95f && viewport.y > 0.05f && viewport.y < 0.95f;
            if (onScreen && !showOnScreen)
                return;

            Vector2 local;
            float angle;
            if (onScreen)
            {
                local = new Vector2((viewport.x - 0.5f) * size.x, (viewport.y - 0.5f) * size.y + 40f);
                angle = -90f;
            }
            else
            {
                Vector2 direction = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f);
                if (direction.sqrMagnitude < 0.0001f)
                    direction = Vector2.up;
                Vector2 half = size * 0.5f - new Vector2(EdgeMargin, EdgeMargin);
                float stretch = Mathf.Min(half.x / Mathf.Max(0.0001f, Mathf.Abs(direction.x * size.x)),
                    half.y / Mathf.Max(0.0001f, Mathf.Abs(direction.y * size.y)));
                local = new Vector2(direction.x * size.x, direction.y * size.y) * stretch;
                angle = Mathf.Atan2(direction.y * size.y, direction.x * size.x) * Mathf.Rad2Deg;
            }

            Arrow arrow = Next();
            arrow.Root.anchoredPosition = local;
            arrow.Root.localScale = Vector3.one * scale;
            arrow.Icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            arrow.Icon.color = color;
            arrow.Label.text = label;
            arrow.Label.color = color;
            // The label sits on the inner side of the arrow, toward the screen centre.
            float radians = angle * Mathf.Deg2Rad;
            arrow.Label.rectTransform.anchoredPosition = -new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * 42f;
        }

        private Arrow Next()
        {
            if (_used == _arrows.Count)
                _arrows.Add(CreateArrow());

            Arrow arrow = _arrows[_used++];
            arrow.Root.gameObject.SetActive(true);
            return arrow;
        }

        private Arrow CreateArrow()
        {
            var root = new GameObject("Arrow", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(_root, false);
            root.sizeDelta = new Vector2(48f, 48f);

            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            icon.rectTransform.SetParent(root, false);
            icon.rectTransform.sizeDelta = new Vector2(48f, 48f);
            icon.sprite = ArrowSprite();
            icon.raycastTarget = false;

            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.rectTransform.SetParent(root, false);
            label.rectTransform.sizeDelta = new Vector2(90f, 40f);
            label.font = _font;
            label.fontSize = 28;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);
            return new Arrow { Root = root, Icon = icon, Label = label };
        }

        /// <summary>A solid triangle pointing right (+X), drawn once.</summary>
        internal static Sprite ArrowSprite()
        {
            if (_arrowSprite != null)
                return _arrowSprite;

            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Inside when the distance from the centre line shrinks toward the tip on the right.
                    float halfHeight = (size - 1 - x) * 0.5f;
                    float distance = Mathf.Abs(y - (size - 1) * 0.5f);
                    float alpha = Mathf.Clamp01(halfHeight - distance + 0.5f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply();
            _arrowSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _arrowSprite;
        }

        private sealed class Arrow
        {
            public RectTransform Root;
            public Image Icon;
            public Text Label;
        }
    }
}
