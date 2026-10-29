using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.Home
{
    /// <summary>
    /// NPC trên map Home. Người chơi đứng trong <see cref="interactRadius"/> thì NPC sáng tên và nút Tương tác hiện ra;
    /// chạm vào NPC thì nhân vật đi tới rồi mở tính năng. NPC có <see cref="HomeFeature.None"/> chỉ để trang trí.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeNpc : MonoBehaviour
    {
        [SerializeField] private HomeFeature feature;
        [SerializeField] private string displayName;
        [SerializeField, Min(0.1f)] private float interactRadius = 0.6f;
        [Tooltip("Chỗ nhân vật đứng khi nói chuyện, tính từ vị trí NPC.")]
        [SerializeField] private Vector2 interactOffset = new Vector2(0f, -0.3f);
        [SerializeField] private Text label;
        [SerializeField] private Color labelColor = new Color(1f, 0.94f, 0.82f);
        [SerializeField] private Color highlightColor = new Color(1f, 0.85f, 0.25f);

        public HomeFeature Feature => feature;
        public string DisplayName => displayName;
        public bool IsInteractable => feature != HomeFeature.None;
        public Vector2 InteractPoint => (Vector2)transform.position + interactOffset;

        private void Awake()
        {
            if (label != null)
                label.text = displayName;
            SetHighlighted(false);
        }

        public bool IsInRange(Vector2 position)
            => IsInteractable && (position - InteractPoint).sqrMagnitude <= interactRadius * interactRadius;

        public void SetHighlighted(bool highlighted)
        {
            if (label != null)
                label.color = highlighted ? highlightColor : labelColor;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(InteractPoint, interactRadius);
        }
    }
}
