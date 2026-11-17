using System.Collections.Generic;
using Fusion;
using Gameplay.Combat;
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

    /// <summary>
    /// Default keeps the original pipeline (Targeting / projectile / chain / channel / ground target).
    /// Every other value is handled by its own ISkillHitShape (Gameplay.Combat.Shapes).
    /// </summary>
    public enum SkillHitShape
    {
        Default = 0,
        /// <summary>Fan in front of the caster: Hit Radius, Cone Angle.</summary>
        Cone,
        /// <summary>Straight strip along the aim that pierces everything: Line Length, Line Width.</summary>
        Line,
        /// <summary>The caster dashes along the aim and hits everything on the way (Hit Radius).</summary>
        Dash,
        /// <summary>Area that stays for Zone Duration and hits every Zone Tick Interval (Hit Radius).</summary>
        Zone,
        /// <summary>Hits one target, then jumps to the closest other one Bounce Count times.</summary>
        Bounce,
        /// <summary>No targets: only Self Effects.</summary>
        Self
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
        [Tooltip("Rotate the visual 180 degrees around Z when facing left (only matters for the CharacterRoot anchor).")]
        [FormerlySerializedAs("mirrorXWithFacing")]
        [SerializeField] private bool rotateWithFacing = true;
        [Tooltip("SkillPosition anchor: distance from the shared orbit center to spawn the visual. 0 = the controller's orbit radius.")]
        [SerializeField, Min(0f)] private float orbitRadius;

        [Header("Projectile")]
        [Tooltip("World units per second the skill travels along the aim. 0 = not a projectile (instant hit at the anchor).")]
        [SerializeField, Min(0f)] private float projectileSpeed;
        [Tooltip("Distance the projectile flies before it disappears. Every enemy it passes (Hit Radius) is hit once.")]
        [SerializeField, Min(0.1f)] private float projectileRange = 6f;
        [Tooltip("Seconds from the cast until the projectile leaves (the release frame of the Cast Animation). 0 = immediate.")]
        [SerializeField, Min(0f)] private float releaseDelay;
        [Tooltip("Projectiles fired at once, fanned evenly across Projectile Spread Angle around the aim.")]
        [SerializeField, Min(1)] private int projectileCount = 1;
        [Tooltip("Total fan angle in degrees between the outermost projectiles.")]
        [SerializeField, Range(0f, 360f)] private float projectileSpreadAngle = 40f;

        [Header("Summon")]
        [Tooltip("Networked object (with a Summon component) the server spawns on the hit center, owned by the caster. Leave Visual Prefab empty: the summon is its own visual.")]
        [SerializeField] private NetworkObject summonPrefab;
        [Tooltip("Seconds the summon stays before the server despawns it. 0 = until the match ends.")]
        [SerializeField, Min(0f)] private float summonDuration = 8f;
        [Tooltip("Summons spawned per cast at skill level 1, side by side across the aim (e.g. wall pieces).")]
        [SerializeField, Min(1)] private int summonCount = 1;
        [Tooltip("Extra summons per skill level above 1.")]
        [SerializeField, Min(0)] private int summonCountPerLevel;
        [Tooltip("Distance between two neighbouring summons of one cast.")]
        [SerializeField, Min(0f)] private float summonSpacing = 0.2f;
        [Tooltip("On: the pieces stand on a curve around the caster (same distance from it, Summon Spacing apart along " +
                 "the curve, each facing out). Off: a straight line across the aim.")]
        [SerializeField] private bool summonArc;

        [Header("Chain (explosions along the aim)")]
        [Tooltip("Explosions placed one after another along the aim, each a separate hit (Hit Radius). 0 or 1 = no chain. " +
                 "Explosions keep the prefab's own orientation (only Local Euler Angles / Local Position, in world space).")]
        [SerializeField, Min(0)] private int chainCount;
        [Tooltip("Distance from the shared orbit center to the first explosion.")]
        [SerializeField, Min(0f)] private float chainStartRadius = 0.3f;
        [Tooltip("Distance between two consecutive explosions.")]
        [SerializeField, Min(0f)] private float chainSpacing = 0.18f;
        [Tooltip("Seconds between two consecutive explosions.")]
        [SerializeField, Min(0f)] private float chainInterval = 0.08f;
        [Tooltip("On: each explosion turns with the aim (e.g. slashes). Off: keeps the prefab's authored orientation (e.g. falling bolts).")]
        [SerializeField] private bool chainRotatesWithAim;
        [Tooltip("Below 360: each explosion only hits the fan of this angle facing the aim, apex on the explosion " +
                 "(match a fan aim indicator). 360 = full circle.")]
        [SerializeField, Range(1f, 360f)] private float chainConeAngle = 360f;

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
        [Tooltip("Hold the button to aim (shows the aim indicator, player slows down); the skill casts on release. Mana and cooldown apply on release.")]
        [SerializeField] private bool releaseToCast;
        [SerializeField] private GameObject aimIndicatorPrefab;
        [Tooltip("Distance from the shared orbit center to the aim indicator's pivot.")]
        [SerializeField, Min(0f)] private float aimIndicatorRadius = 1.4f;
        [Tooltip("Scale of the aim indicator, e.g. to stretch a cone to the projectile's range.")]
        [SerializeField, Min(0.01f)] private float aimIndicatorScale = 1f;
        [Tooltip("Extra rotation of the indicator; the indicator is turned so its local +X follows the aim before this is applied.")]
        [SerializeField] private Vector3 aimIndicatorEulerAngles = new Vector3(0f, 0f, -90f);

        [Header("Ground Target (aim a spot)")]
        [Tooltip("> 0: the skill lands on the aimed spot, up to this distance from the player. The drag length picks the distance " +
                 "(a full drag reaches the edge). The Aim Indicator marks the spot; the hit and the visual are placed there.")]
        [SerializeField, Min(0f)] private float targetRange;
        [Tooltip("Ground target only: circle shown around the player while aiming (its radius should match Target Range).")]
        [SerializeField] private GameObject rangeIndicatorPrefab;
        [Tooltip("Ground target only: seconds the visual stays on the spot after release, independent of Cast Duration. " +
                 "0 = the prefab's own length.")]
        [SerializeField, Min(0f)] private float visualDuration;

        [Header("Hit Shape")]
        [Tooltip("Default = the original pipeline above. Other shapes ignore Targeting, Projectile and Chain.")]
        [SerializeField] private SkillHitShape hitShape = SkillHitShape.Default;
        [Tooltip("Cone: full angle in degrees (radius = Hit Radius).")]
        [SerializeField, Range(1f, 360f)] private float coneAngle = 90f;
        [Tooltip("Line: length from the skill pivot along the aim.")]
        [SerializeField, Min(0.05f)] private float lineLength = 3f;
        [Tooltip("Line: full width of the strip.")]
        [SerializeField, Min(0.01f)] private float lineWidth = 0.3f;
        [Tooltip("Dash: distance travelled along the aim.")]
        [SerializeField, Min(0f)] private float dashDistance = 1.5f;
        [Tooltip("Dash: seconds the dash lasts.")]
        [SerializeField, Min(0.01f)] private float dashDuration = 0.2f;
        [Tooltip("Zone: seconds the area stays.")]
        [SerializeField, Min(0.01f)] private float zoneDuration = 3f;
        [Tooltip("Zone: seconds between two hits. Turret summon: seconds between two shots.")]
        [SerializeField, Min(0.05f)] private float zoneTickInterval = 0.5f;
        [Tooltip("Bounce: jumps after the first target.")]
        [SerializeField, Min(0)] private int bounceCount = 3;
        [Tooltip("Bounce: max distance of each jump.")]
        [SerializeField, Min(0.01f)] private float bounceRadius = 1.5f;
        [Tooltip("Seconds between the cast and the hit (hit shapes and summons; the VFX waits too). 0 = immediate. " +
                 "Projectiles use Release Delay instead. Time it to the frame of the cast animation where the shot leaves the hand.")]
        [SerializeField, Min(0f)] private float hitDelay;
        [Tooltip("Shown on the hit spot during Hit Delay (optional).")]
        [SerializeField] private GameObject warningPrefab;
        [Tooltip("> 0: without an explicit aim, aim at the selected / closest enemy within this range.")]
        [SerializeField, Min(0f)] private float autoAimRange;

        [Header("Turret (summon that shoots; needs Summon Prefab)")]
        [Tooltip("Radius around the turret in which it looks for the closest hostile to shoot.")]
        [SerializeField, Min(0.1f)] private float turretRange = 1.8f;
        [Tooltip("World units per second of each shot.")]
        [SerializeField, Min(0.1f)] private float turretShotSpeed = 5f;
        [Tooltip("Distance each shot flies before it disappears.")]
        [SerializeField, Min(0.1f)] private float turretShotRange = 2.2f;
        [Tooltip("Radius of each shot's authoritative hitbox. Max Targets above limits how many hostiles a shot can hit (0 = pierces).")]
        [SerializeField, Min(0.01f)] private float turretShotHitRadius = 0.12f;
        [Tooltip("Visual of a shot; faces +X, turned toward the shot direction.")]
        [SerializeField] private GameObject turretShotPrefab;
        [SerializeField] private Vector3 turretShotEulerAngles;

        [Header("Status Effects")]
        [Tooltip("Applied to every target the skill hits.")]
        [SerializeField] private StatusEffectSpec[] targetEffects = new StatusEffectSpec[0];
        [Tooltip("Applied to the caster when the cast succeeds.")]
        [SerializeField] private StatusEffectSpec[] selfEffects = new StatusEffectSpec[0];
        [Tooltip("> 0: Self Effects also go to every allied player within this radius of the caster (team buffs).")]
        [SerializeField, Min(0f)] private float allyRadius;

        [Header("Cast Animation")]
        [Tooltip("Animator state played while casting standing still. Empty or missing in the controller = default cast animation.")]
        [SerializeField] private string castAnimationStand = "";
        [Tooltip("Animator state played while casting on the move. Empty or missing = default cast animation.")]
        [SerializeField] private string castAnimationMove = "";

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
        public float OrbitRadius => Mathf.Max(0f, orbitRadius);
        public float ProjectileSpeed => Mathf.Max(0f, projectileSpeed);
        public float ProjectileRange => Mathf.Max(0.1f, projectileRange);
        public bool IsProjectile => projectileSpeed > 0f;
        public float ProjectileLifetime => IsProjectile ? ProjectileRange / ProjectileSpeed : 0f;
        public float ReleaseDelay => IsProjectile ? Mathf.Max(0f, releaseDelay) : 0f;
        public int ProjectileCount => Mathf.Max(1, projectileCount);

        /// <summary>Degrees projectile <paramref name="index"/> turns from the aim (fanned evenly, centered).</summary>
        public float GetProjectileAngleOffset(int index)
        {
            int count = ProjectileCount;
            return count > 1 ? -projectileSpreadAngle * 0.5f + projectileSpreadAngle * index / (count - 1) : 0f;
        }
        public NetworkObject SummonPrefab => summonPrefab;
        public float SummonDuration => Mathf.Max(0f, summonDuration);
        public float SummonSpacing => Mathf.Max(0f, summonSpacing);

        public bool SummonArc => summonArc;

        public int GetSummonCount(int skillLevel)
        {
            return Mathf.Max(1, summonCount) + Mathf.Max(0, skillLevel - 1) * Mathf.Max(0, summonCountPerLevel);
        }

        /// <summary>
        /// Where summon piece <paramref name="index"/> of <paramref name="count"/> stands and the angle it faces (degrees).
        /// The row is centered on <paramref name="center"/>: a straight line across <paramref name="facing"/>, or with
        /// Summon Arc a curve around <paramref name="pivot"/> through the center. The server, the aim indicator and the
        /// preview all place pieces with this, so they always line up.
        /// </summary>
        public void GetSummonPiecePose(Vector2 pivot, Vector2 center, Vector2 facing, int index, int count,
            out Vector2 position, out float angle)
        {
            float offset = (index - (count - 1) * 0.5f) * SummonSpacing;
            Vector2 radial = center - pivot;
            float radius = radial.magnitude;
            if (summonArc && radius > 0.0001f)
            {
                // Arc length = Summon Spacing between neighbours.
                angle = Mathf.Atan2(radial.y, radial.x) * Mathf.Rad2Deg + offset / radius * Mathf.Rad2Deg;
                float radians = angle * Mathf.Deg2Rad;
                position = pivot + new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * radius;
                return;
            }

            Vector2 direction = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
            angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            position = center + new Vector2(-direction.y, direction.x) * offset;
        }
        public bool IsChain => chainCount > 1;
        public int ChainCount => Mathf.Max(0, chainCount);
        public float ChainStartRadius => Mathf.Max(0f, chainStartRadius);
        public float ChainSpacing => Mathf.Max(0f, chainSpacing);
        public float ChainInterval => Mathf.Max(0f, chainInterval);
        public bool ChainRotatesWithAim => chainRotatesWithAim;
        public float ChainConeAngle => Mathf.Clamp(chainConeAngle, 1f, 360f);
        public bool ReleaseToCast => releaseToCast;
        public GameObject AimIndicatorPrefab => aimIndicatorPrefab;
        public float AimIndicatorRadius => Mathf.Max(0f, aimIndicatorRadius);
        public float AimIndicatorScale => Mathf.Max(0.01f, aimIndicatorScale);
        public Vector3 AimIndicatorEulerAngles => aimIndicatorEulerAngles;
        public bool IsGroundTargeted => targetRange > 0f;
        public float TargetRange => Mathf.Max(0f, targetRange);
        public GameObject RangeIndicatorPrefab => rangeIndicatorPrefab;
        public float VisualDuration => Mathf.Max(0f, visualDuration);
        public float ManaCost => Mathf.Max(0f, manaCost);
        public float Cooldown => Mathf.Max(0f, cooldown);
        public float BaseDamage => Mathf.Max(0f, baseDamage);
        public float CastDuration => Mathf.Max(0.01f, castDuration);
        public float HitRadius => Mathf.Max(0.01f, hitRadius);
        public LayerMask TargetLayers => targetLayers;
        public Vector2 HitOffset => hitOffset;
        public SkillHitShape HitShape => hitShape;
        public bool UsesHitShape => hitShape != SkillHitShape.Default;
        public float ConeAngle => Mathf.Clamp(coneAngle, 1f, 360f);
        public float LineLength => Mathf.Max(0.05f, lineLength);
        public float LineWidth => Mathf.Max(0.01f, lineWidth);
        public float DashDistance => Mathf.Max(0f, dashDistance);
        public float DashDuration => Mathf.Max(0.01f, dashDuration);
        public float ZoneDuration => Mathf.Max(0.01f, zoneDuration);
        public float ZoneTickInterval => Mathf.Max(0.05f, zoneTickInterval);
        public int BounceCount => Mathf.Max(0, bounceCount);
        public float BounceRadius => Mathf.Max(0.01f, bounceRadius);
        public float HitDelay => Mathf.Max(0f, hitDelay);
        public GameObject WarningPrefab => warningPrefab;
        public float AutoAimRange => Mathf.Max(0f, autoAimRange);
        public float TurretRange => Mathf.Max(0.1f, turretRange);
        public float TurretShotSpeed => Mathf.Max(0.1f, turretShotSpeed);
        public float TurretShotRange => Mathf.Max(0.1f, turretShotRange);
        public float TurretShotHitRadius => Mathf.Max(0.01f, turretShotHitRadius);
        public GameObject TurretShotPrefab => turretShotPrefab;
        public Vector3 TurretShotEulerAngles => turretShotEulerAngles;
        public IReadOnlyList<StatusEffectSpec> TargetEffects => targetEffects ?? System.Array.Empty<StatusEffectSpec>();
        public IReadOnlyList<StatusEffectSpec> SelfEffects => selfEffects ?? System.Array.Empty<StatusEffectSpec>();
        public float AllyRadius => Mathf.Max(0f, allyRadius);
        public string CastAnimationStand => castAnimationStand ?? string.Empty;
        public string CastAnimationMove => castAnimationMove ?? string.Empty;

        /// <summary>Ground target: offset from the player to the aimed spot. Aim length 0..1 = fraction of Target Range.</summary>
        public Vector2 GetGroundTargetOffset(Vector2 aim)
        {
            return Vector2.ClampMagnitude(aim, 1f) * TargetRange;
        }

        public float GetDamageMultiplierForLevel(int skillLevel)
        {
            return 1f + Mathf.Max(0, skillLevel - 1) * Mathf.Max(0f, damageBonusPerLevel);
        }

        public float GetCooldownMultiplierForLevel(int skillLevel)
        {
            return Mathf.Clamp01(1f - Mathf.Max(0, skillLevel - 1) * cooldownReductionPerLevel);
        }

        private void OnValidate()
        {
            if (UsesHitShape && (IsProjectile || IsChain))
                Debug.LogWarning($"{name}: Hit Shape {hitShape} ignores Projectile Speed / Chain Count; clear one of them.", this);
        }
    }
}
