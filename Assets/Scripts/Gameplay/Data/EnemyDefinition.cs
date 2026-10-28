using Fusion;
using UnityEngine;

namespace Gameplay.Data
{
    public enum EnemyTier
    {
        Normal = 0,
        Elite = 1,
        MiniBoss = 2,
        Boss = 3
    }

    /// <summary>
    /// Gameplay data for one enemy type. The prefab is an existing art prefab from Assets/Clone
    /// with NetworkObject/EnemyController added; its CharacterStats profile holds base stats and
    /// this asset holds rewards and AI tuning. Wave multipliers scale stats at spawn time.
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyDefinition", menuName = "Gameplay/Enemies/Enemy Definition")]
    public sealed class EnemyDefinition : ScriptableObject
    {
        [SerializeField] private string displayName = "Enemy";
        [SerializeField] private NetworkObject prefab;
        [SerializeField] private EnemyTier tier = EnemyTier.Normal;

        [Header("Rewards (temporary balancing values)")]
        [SerializeField, Min(0)] private int experience = 10;
        [SerializeField, Range(0f, 1f)] private float dropChance = 0.35f;
        [SerializeField] private RewardTable dropTable;
        [Tooltip("Optional team chest spawned on death (mini boss chest).")]
        [SerializeField] private RewardTable chestTable;

        [Header("Combat (temporary balancing values)")]
        [SerializeField, Min(0.05f)] private float attackRange = 0.25f;
        [SerializeField, Min(0.05f)] private float attackInterval = 1.2f;
        [Tooltip("Telegraph before the hit lands (seconds).")]
        [SerializeField, Min(0f)] private float attackWindup = 0.35f;
        [SerializeField, Min(0.01f)] private float bodyRadius = 0.12f;
        [Tooltip("Defend-core mode: a living player this close pulls the enemy off the core.")]
        [SerializeField, Min(0f)] private float aggroRadius = 1f;

        public string DisplayName => displayName;
        public NetworkObject Prefab => prefab;
        public EnemyTier Tier => tier;
        public int Experience => Mathf.Max(0, experience);
        public float DropChance => Mathf.Clamp01(dropChance);
        public RewardTable DropTable => dropTable;
        public RewardTable ChestTable => chestTable;
        public float AttackRange => attackRange;
        public float AttackInterval => attackInterval;
        public float AttackWindup => attackWindup;
        public float BodyRadius => bodyRadius;
        public float AggroRadius => aggroRadius;
        public bool IsBossLike => tier == EnemyTier.MiniBoss || tier == EnemyTier.Boss;
    }
}
