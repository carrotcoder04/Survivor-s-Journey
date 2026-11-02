using UnityEngine;

namespace Gameplay.Environment
{
    /// <summary>
    /// Vùng đi được của map trận đấu (dựng bằng Tools > Map > Build Battle Map). Quái sinh ra ngoài vùng này
    /// được kéo vào trong để không đứng trong tường hay ngoài map.
    /// </summary>
    public class BattleMapBounds : MonoBehaviour
    {
        [SerializeField] private Rect walkableArea = new Rect(-6f, -4f, 12f, 8f);

        public static BattleMapBounds Current { get; private set; }

        public Rect WalkableArea => walkableArea;

        private void OnEnable() => Current = this;

        private void OnDisable()
        {
            if (Current == this)
                Current = null;
        }

        /// <summary>Kéo điểm vào trong vùng đi được của map hiện tại; không có map thì giữ nguyên.</summary>
        public static Vector2 Clamp(Vector2 position)
        {
            if (Current == null)
                return position;

            Rect area = Current.walkableArea;
            return new Vector2(Mathf.Clamp(position.x, area.xMin, area.xMax), Mathf.Clamp(position.y, area.yMin, area.yMax));
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(walkableArea.center, walkableArea.size);
        }
    }
}
