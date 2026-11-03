using UnityEngine;
using UnityEngine.Rendering;

namespace Gameplay
{
    /// <summary>
    /// Battle draw order, one scale for everything that stands on the map (top-down 3/4 view): whatever stands lower on
    /// the screen (smaller y) draws over what stands behind it. Order = -y * 100, so a 9-unit map spans about ±450:
    ///   map floor / water / carpet / walls: -1000 .. -950 (BattleMapSetup)
    ///   ground marks (attack telegraphs, zones on the floor): <see cref="GroundOrder"/>
    ///   players, enemies, summons, the core, loot, props: -y * 100 (this component)
    ///   skill effects in the air: <see cref="EffectOrder"/>; hit effects, health bars, damage numbers above those.
    /// A SortingGroup keeps each actor's own sprites (body, weapon, head bar) together.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SortingGroup))]
    public sealed class DepthSort : MonoBehaviour
    {
        public const int GroundOrder = -900;
        public const int EffectOrder = 1000;
        public const int HitEffectOrder = 1100;
        public const int HealthBarOrder = 1200;
        public const int DamageNumberOrder = 1300;

        [Tooltip("Static objects (props) compute their order once.")]
        [SerializeField] private bool isStatic;

        private SortingGroup _group;

        public static int OrderAt(float y) => -Mathf.RoundToInt(y * 100f);

        /// <summary>Adds depth sorting to an actor at runtime (moving unless <paramref name="isStatic"/>).</summary>
        public static DepthSort Attach(GameObject target, bool isStatic = false)
        {
            if (target == null)
                return null;

            DepthSort sort = target.GetComponent<DepthSort>();
            if (sort == null)
            {
                if (target.GetComponent<SortingGroup>() == null)
                    target.AddComponent<SortingGroup>();
                sort = target.AddComponent<DepthSort>();
            }

            sort.isStatic = isStatic;
            sort.Apply();
            return sort;
        }

        /// <summary>Puts a whole effect (all its renderers) at one draw order, e.g. above every actor.</summary>
        public static void SetEffectOrder(GameObject effect, int order)
        {
            if (effect == null)
                return;

            SortingGroup group = effect.GetComponent<SortingGroup>();
            if (group == null)
                group = effect.AddComponent<SortingGroup>();
            group.sortingOrder = order;
        }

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
            if (_group == null)
                _group = GetComponent<SortingGroup>();
            _group.sortingOrder = OrderAt(transform.position.y);
        }
    }
}
