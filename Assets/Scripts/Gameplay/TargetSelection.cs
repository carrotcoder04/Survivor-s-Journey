using System.Collections.Generic;
using Fusion;
using Network.Photon;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Gameplay
{
    /// <summary>
    /// Local-only enemy selection: tap/click an enemy to select it, tap empty ground to clear.
    /// The HUD shows the selection; FusionInputCollector sends its id so the basic attack prefers it.
    /// Nothing here is replicated, so each player sees only their own selection.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TargetSelection : MonoBehaviour
    {
        [Tooltip("World radius around the tap that still counts as touching an enemy.")]
        [SerializeField, Min(0f)] private float pickRadius = 0.15f;
        [Tooltip("Optional ring drawn under the selected enemy.")]
        [SerializeField] private SpriteRenderer marker;

        private static readonly Collider2D[] PickBuffer = new Collider2D[16];
        private static readonly List<RaycastResult> UiHits = new List<RaycastResult>();
        private static PointerEventData UiPointer;

        public static EnemyController Selected { get; private set; }

        public static NetworkId SelectedId =>
            Selected != null && Selected.Object != null && Selected.Object.IsValid ? Selected.Object.Id : default;

        private void OnDisable()
        {
            Select(null);
        }

        private void Update()
        {
            if (TryGetTap(out Vector2 screenPoint))
                Select(PickEnemy(screenPoint));

            // Object validity first: networked state must not be read after despawn.
            if (Selected != null && (Selected.Object == null || !Selected.Object.IsValid || !Selected.IsAlive))
                Select(null);

            UpdateMarker();
        }

        private static bool TryGetTap(out Vector2 screenPoint)
        {
            screenPoint = default;
            for (int index = 0; index < Input.touchCount; index++)
            {
                Touch touch = Input.GetTouch(index);
                if (touch.phase != TouchPhase.Began || IsOverUi(touch.position))
                    continue;

                screenPoint = touch.position;
                return true;
            }

            if (Input.touchCount > 0 || !Input.GetMouseButtonDown(0) || IsOverUi(Input.mousePosition))
                return false;

            screenPoint = Input.mousePosition;
            return true;
        }

        /// <summary>
        /// Joystick, skill buttons and other HUD widgets never change the selection. Raycasts the UI
        /// directly: IsPointerOverGameObject(fingerId) is unreliable for touches on their Began frame.
        /// </summary>
        private static bool IsOverUi(Vector2 screenPoint)
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null)
                return false;

            UiPointer ??= new PointerEventData(eventSystem);
            UiPointer.position = screenPoint;
            UiHits.Clear();
            eventSystem.RaycastAll(UiPointer, UiHits);
            return UiHits.Count > 0;
        }

        private EnemyController PickEnemy(Vector2 screenPoint)
        {
            Camera camera = Camera.main;
            if (camera == null)
                return null;

            Vector2 world = camera.ScreenToWorldPoint(screenPoint);
            int hits = Physics2D.OverlapCircleNonAlloc(world, pickRadius, PickBuffer);
            EnemyController closest = null;
            float closestDistance = float.PositiveInfinity;
            for (int index = 0; index < hits; index++)
            {
                Collider2D hit = PickBuffer[index];
                PickBuffer[index] = null;
                EnemyController enemy = hit != null ? hit.GetComponentInParent<EnemyController>() : null;
                if (enemy == null || !enemy.IsAlive)
                    continue;

                float distance = (hit.ClosestPoint(world) - world).sqrMagnitude;
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closest = enemy;
                }
            }

            return closest;
        }

        /// <summary>Selects an enemy from code (auto battle); the player's own tap still replaces it.</summary>
        public static void SetSelected(EnemyController enemy)
        {
            Select(enemy);
        }

        private static void Select(EnemyController enemy)
        {
            Selected = enemy;
        }

        private void UpdateMarker()
        {
            if (marker == null)
                return;

            bool visible = Selected != null;
            if (marker.enabled != visible)
                marker.enabled = visible;
            if (visible)
            {
                Vector3 position = Selected.transform.position;
                marker.transform.position = new Vector3(position.x, position.y, marker.transform.position.z);
            }
        }
    }
}
