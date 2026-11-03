using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Fills the width of a scrolling item grid evenly: as many columns as fit at the authored cell size, then the cells
    /// grow so the row spans the whole viewport (no empty strip on the right, same margin on both sides). The cell keeps
    /// its authored aspect ratio. Follows resolution and safe-area changes.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(GridLayoutGroup))]
    public sealed class GridAutoFit : MonoBehaviour
    {
        private GridLayoutGroup _grid;
        private Vector2 _baseCell;
        private float _appliedWidth = -1f;

        private void Awake()
        {
            _grid = GetComponent<GridLayoutGroup>();
            _baseCell = _grid.cellSize;
        }

        private void LateUpdate()
        {
            var rect = (RectTransform)transform;
            float width = rect.rect.width;
            if (width <= 0f || Mathf.Approximately(width, _appliedWidth))
                return;

            _appliedWidth = width;
            float inner = width - _grid.padding.left - _grid.padding.right;
            int columns = Mathf.Max(1, Mathf.FloorToInt((inner + _grid.spacing.x) / (_baseCell.x + _grid.spacing.x)));
            float cellWidth = (inner - _grid.spacing.x * (columns - 1)) / columns;
            _grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _grid.constraintCount = columns;
            _grid.childAlignment = TextAnchor.UpperCenter;
            _grid.cellSize = new Vector2(cellWidth, cellWidth * _baseCell.y / _baseCell.x);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            for (int index = 0; index < SceneManager.sceneCount; index++)
                ApplyToScene(SceneManager.GetSceneAt(index));
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyToScene(scene);

        /// <summary>Every grid that is the content of a vertical scroll view (bag, warehouse, shop...).</summary>
        private static void ApplyToScene(Scene scene)
        {
            if (!scene.isLoaded)
                return;

            var scrolls = new List<ScrollRect>();
            foreach (GameObject root in scene.GetRootGameObjects())
                root.GetComponentsInChildren(true, scrolls);

            foreach (ScrollRect scroll in scrolls)
            {
                if (scroll.content != null && scroll.content.TryGetComponent(out GridLayoutGroup _)
                    && !scroll.content.TryGetComponent(out GridAutoFit _))
                {
                    scroll.content.gameObject.AddComponent<GridAutoFit>();
                }
            }
        }
    }
}
