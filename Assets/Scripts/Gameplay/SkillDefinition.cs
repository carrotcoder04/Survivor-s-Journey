using UnityEngine;
using UnityEngine.Serialization;

namespace Gameplay
{
    public enum SkillVisualAnchor
    {
        SkillPosition,
        CharacterRoot
    }

    public enum SkillVisualSpace
    {
        FollowAnchor,
        WorldSpace
    }

    public enum SkillTargeting
    {
        /// <summary>One living enemy closest to the hit center (Fire Blow's original behaviour).</summary>
        ClosestSingle = 0,
        /// <summary>Every living enemy inside the hit radius, up to Max Targets.</summary>
        AllInRadius = 1
    }

    public enum SkillDamageSource
    {
        /// <summary>baseDamage x SkillDamage stat (skills).</summary>
        SkillPower = 0,
        /// <summary>Attack stat x attackPowerMultiplier (basic attack, uses CalculateBasicAttack).</summary>
        AttackPower = 1
    }

    /// <summary>
    /// Data-only description of a skill. Visual systems read only the visual fields;
    /// gameplay systems read mana, cooldown, and base damage independently.
    /// </summary>
    [CreateAssetMenu(fileName = "SkillDefinition", menuName = "Gameplay/Skills/Skill Definition")]
    public sealed class SkillDefinition : ScriptableObject
    {
        [Header("Presentation")]
        [SerializeField] private string displayName;
        [SerializeField] private Sprite icon;
        [Tooltip("Play the hero cast animation (HeroSkillAttackStand/Move) while the skill is active.")]
        [SerializeField] private bool playsCastAnimation = true;

        [Header("Visual")]
        [SerializeField] private GameObject visualPrefab;
        [SerializeField] private SkillVisualAnchor anchor = SkillVisualAnchor.SkillPosition;
        [SerializeField] private SkillVisualSpace space = SkillVisualSpace.FollowAnchor;
        [SerializeField] private Vector3 localPosition;
        [SerializeField] private Vector3 localEulerAngles;
        [Tooltip("Rotate the visual 180 degrees around Z when facing left.")]
        [FormerlySerializedAs("mirrorXWithFacing")]
        [SerializeField] private bool rotateWithFacing = true;

        [Header("Gameplay")]
        [Tooltip("Mana consumed each time the skill is cast.")]
        [SerializeField, Min(0f)] private float manaCost = 20f;
        [Tooltip("Base cooldown in seconds before Cooldown Reduction is applied.")]
        [SerializeField, Min(0f)] private float cooldown = 2f;
        [Tooltip("Base damage before Skill Damage and critical modifiers are applied.")]
        [SerializeField, Min(0f)] private float baseDamage = 30f;
        [Tooltip("Authoritative duration of the skill state in seconds.")]
        [SerializeField, Min(0.01f)] private float castDuration = 1f;
        [Tooltip("Radius of the authoritative 2D hitbox around the skill anchor.")]
        [SerializeField, Min(0.01f)] private float hitRadius = 1.25f;
        [Tooltip("Only colliders on these layers can receive this skill.")]
        [SerializeField] private LayerMask targetLayers = ~0;
        [Tooltip("Offset from the selected skill anchor used for hit detection.")]
        [SerializeField] private Vector2 hitOffset;
        [SerializeField] private SkillTargeting targeting = SkillTargeting.ClosestSingle;
        [Tooltip("AllInRadius only. 0 = unlimited.")]
        [SerializeField, Min(0)] private int maxTargets;
        [SerializeField] private SkillDamageSource damageSource = SkillDamageSource.SkillPower;
        [Tooltip("AttackPower only: multiplier applied to the Attack stat.")]
        [SerializeField, Min(0f)] private float attackPowerMultiplier = 1f;
        [Tooltip("Use 1 / AttackSpeed as the cooldown instead of Cooldown (basic attack).")]
        [SerializeField] private bool useAttackSpeedAsCooldown;
        [Tooltip("Basic attack only fires when a target is inside the hit radius.")]
        [SerializeField] private bool requiresTarget;

        [Header("Channel (hold to cast)")]
        [Tooltip("Hold the button to keep casting. Mana Cost and Base Damage apply per tick; Cooldown starts on release.")]
        [SerializeField] private bool channeled;
        [Tooltip("Seconds between damage ticks while channeling. The first tick fires on press.")]
        [SerializeField, Min(0.05f)] private float channelTickInterval = 0.25f;
        [Tooltip("Maximum channel time in seconds. 0 = until released or out of mana.")]
        [SerializeField, Min(0f)] private float maxChannelDuration;

        [Header("Aim")]
        [Tooltip("Aim by dragging from the skill button (or toward the mouse for the keyboard key). The VFX and hitbox turn with the aim.")]
        [SerializeField] private bool aimable;
        [Tooltip("Aimable only: distance from the skill pivot to the hit center along the aim direction.")]
        [SerializeField, Min(0f)] private float aimHitDistance = 1f;

        [Header("Skill Level (1-4)")]
        [Tooltip("Damage bonus per level above 1 (0.25 = +25% per level). Temporary balancing value.")]
        [SerializeField, Min(0f)] private float damageBonusPerLevel = 0.25f;
        [Tooltip("Cooldown reduction per level above 1 (0.05 = -5% per level). Temporary balancing value.")]
        [SerializeField, Range(0f, 0.2f)] private float cooldownReductionPerLevel = 0.05f;

        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public Sprite Icon => icon;
        public bool PlaysCastAnimation => playsCastAnimation;
        public SkillTargeting Targeting => targeting;
        public int MaxTargets => Mathf.Max(0, maxTargets);
        public SkillDamageSource DamageSource => damageSource;
        public float AttackPowerMultiplier => Mathf.Max(0f, attackPowerMultiplier);
        public bool UseAttackSpeedAsCooldown => useAttackSpeedAsCooldown;
        public bool RequiresTarget => requiresTarget;
        public bool Channeled => channeled;
        public bool Aimable => aimable;
        public float AimHitDistance => Mathf.Max(0f, aimHitDistance);
        public float ChannelTickInterval => Mathf.Max(0.05f, channelTickInterval);
        public float MaxChannelDuration => Mathf.Max(0f, maxChannelDuration);
        public GameObject VisualPrefab => visualPrefab;
        public SkillVisualAnchor Anchor => anchor;
        public SkillVisualSpace Space => space;
        public Vector3 LocalPosition => localPosition;
        public Vector3 LocalEulerAngles => localEulerAngles;
        public bool RotateWithFacing => rotateWithFacing;
        public float ManaCost => Mathf.Max(0f, manaCost);
        public float Cooldown => Mathf.Max(0f, cooldown);
        public float BaseDamage => Mathf.Max(0f, baseDamage);
        public float CastDuration => Mathf.Max(0.01f, castDuration);
        public float HitRadius => Mathf.Max(0.01f, hitRadius);
        public LayerMask TargetLayers => targetLayers;
        public Vector2 HitOffset => hitOffset;

        public float GetDamageMultiplierForLevel(int skillLevel)
        {
            return 1f + Mathf.Max(0, skillLevel - 1) * Mathf.Max(0f, damageBonusPerLevel);
        }

        public float GetCooldownMultiplierForLevel(int skillLevel)
        {
            return Mathf.Clamp01(1f - Mathf.Max(0, skillLevel - 1) * cooldownReductionPerLevel);
        }
    }
}
