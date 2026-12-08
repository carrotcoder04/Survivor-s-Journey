using UnityEngine;
using UnityEngine.Rendering;

namespace Gameplay.Home
{
    /// <summary>Vật đứng thấp hơn (y nhỏ hơn) vẽ đè lên vật đứng cao hơn. Vật đứng yên chỉ cần tính một lần.</summary>
    [RequireComponent(typeof(SortingGroup))]
    public sealed class HomeYSort : MonoBehaviour
    {
        // Just above the map (Camp_01 is at -1000) and below every y-sorted character.
        private const int FloorOrder = -990;

        [SerializeField] private bool isStatic = true;
        [SerializeField] private int baseOrder;
        [Tooltip("Flat on the ground (a portal pad): always drawn under characters, whatever its y.")]
        [SerializeField] private bool onFloor;

        private SortingGroup _group;

        private void Awake()
        {
            _group = GetComponent<SortingGroup>();
            Apply();
        }

        private void LateUpdate()
        {
            if (!isStatic)
                Apply();
        }

        private void Apply()
        {
            _group.sortingOrder = onFloor ? FloorOrder : baseOrder - Mathf.RoundToInt(transform.position.y * 100f);
        }
    }
}
