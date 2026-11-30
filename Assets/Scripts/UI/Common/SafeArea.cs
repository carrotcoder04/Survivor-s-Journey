using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Keeps a RectTransform inside <see cref="Screen.safeArea"/> (notches, rounded corners, home indicator) and follows
    /// rotation and resolution changes. On a screen without a notch the safe area is the whole screen, so nothing moves.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private Rect _applied = new Rect(-1f, -1f, -1f, -1f);
        private Vector2Int _screen;

        private void OnEnable() => Apply(true);

        /// <summary>Fits the rect to the safe area now, even if the safe area did not change since the last fit.</summary>
        public void Refit() => Apply(true);

        private void Update() => Apply(false);

        private void Apply(bool force)
        {
            Rect safe = Screen.safeArea;
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (!force && safe == _applied && screen == _screen)
                return;
            if (screen.x <= 0 || screen.y <= 0)
                return;

            _applied = safe;
            _screen = screen;
            var rect = (RectTransform)transform;
            rect.anchorMin = new Vector2(safe.xMin / screen.x, safe.yMin / screen.y);
            rect.anchorMax = new Vector2(safe.xMax / screen.x, safe.yMax / screen.y);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }

    /// <summary>
    /// Puts every screen-space UI inside the safe area without editing scenes: after each scene load, the content of
    /// every root screen-space canvas moves into a "SafeArea" container fitted by <see cref="SafeAreaFitter"/>.
    /// Full-screen backgrounds and dimmers (a graphic stretched over the whole canvas) stay full screen; only their
    /// content moves into a safe container of their own. UI built at runtime calls <see cref="CreateContainer"/>.
    /// </summary>
    public static class SafeArea
    {
        public const string ContainerName = "SafeArea";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            for (int index = 0; index < SceneManager.sceneCount; index++)
                ApplyToScene(SceneManager.GetSceneAt(index));
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyToScene(scene);

        private static void ApplyToScene(Scene scene)
        {
            if (!scene.isLoaded)
                return;

            var canvases = new List<Canvas>();
            foreach (GameObject root in scene.GetRootGameObjects())
                root.GetComponentsInChildren(true, canvases);

            foreach (Canvas canvas in canvases)
            {
                if (canvas != null && canvas.isRootCanvas && canvas.renderMode != RenderMode.WorldSpace)
                    Apply(canvas);
            }
        }

        /// <summary>Moves <paramref name="canvas"/>'s content into the safe area (once).</summary>
        public static void Apply(Canvas canvas)
        {
            var root = (RectTransform)canvas.transform;
            if (root.Find(ContainerName) != null || root.GetComponent<LayoutGroup>() != null)
                return;

            var children = new List<RectTransform>();
            foreach (Transform child in root)
            {
                if (child is RectTransform rect)
                    children.Add(rect);
            }

            RectTransform container = CreateContainer(root);
            int backdropsBefore = 0;
            bool contentSeen = false;
            foreach (RectTransform child in children)
            {
                if (IsFullScreenBackdrop(child))
                {
                    // The backdrop keeps covering the notch area; what sits on it moves into its own safe area.
                    MoveContent(child);
                    if (!contentSeen)
                        backdropsBefore++;
                    continue;
                }

                contentSeen = true;
                child.SetParent(container, false);
            }

            // Backgrounds that were drawn under the content stay under it.
            container.SetSiblingIndex(backdropsBefore);
        }

        /// <summary>A full-size child of <paramref name="parent"/> that stays inside the safe area.</summary>
        public static RectTransform CreateContainer(RectTransform parent)
        {
            var container = new GameObject(ContainerName, typeof(RectTransform), typeof(SafeAreaFitter)).GetComponent<RectTransform>();
            container.SetParent(parent, false);
            // The fitter already ran in OnEnable (on AddComponent, before the parent was set); fit again now that the
            // container is in place. Without this, the container kept full-screen anchors until the safe area changed.
            container.GetComponent<SafeAreaFitter>().Refit();
            return container;
        }

        private static void MoveContent(RectTransform backdrop)
        {
            if (backdrop.Find(ContainerName) != null || backdrop.GetComponent<LayoutGroup>() != null || backdrop.childCount == 0)
                return;

            var content = new List<Transform>();
            foreach (Transform child in backdrop)
                content.Add(child);

            RectTransform container = CreateContainer(backdrop);
            foreach (Transform child in content)
                child.SetParent(container, false);
        }

        /// <summary>A graphic stretched over the whole canvas: a background or a dimmer behind a panel.</summary>
        private static bool IsFullScreenBackdrop(RectTransform rect)
        {
            return rect.anchorMin == Vector2.zero && rect.anchorMax == Vector2.one
                && rect.offsetMin.sqrMagnitude < 1f && rect.offsetMax.sqrMagnitude < 1f
                && rect.GetComponent<Graphic>() != null;
        }
    }
}
