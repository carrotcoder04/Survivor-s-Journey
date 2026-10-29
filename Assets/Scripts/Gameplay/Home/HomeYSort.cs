using UnityEngine;
using UnityEngine.Rendering;

namespace Gameplay.Home
{
    /// <summary>Vật đứng thấp hơn (y nhỏ hơn) vẽ đè lên vật đứng cao hơn. Vật đứng yên chỉ cần tính một lần.</summary>
    [RequireComponent(typeof(SortingGroup))]
    public sealed class HomeYSort : MonoBehaviour
    {
        [SerializeField] private bool isStatic = true;
        [SerializeField] private int baseOrder;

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
            _group.sortingOrder = baseOrder - Mathf.RoundToInt(transform.position.y * 100f);
        }
    }
}
