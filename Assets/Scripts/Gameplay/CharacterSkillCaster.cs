using System.Collections.Generic;
using Gameplay.Combat;
using Gameplay.Combat.Shapes;
using Gameplay.Stats;
using Fusion;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Executes the authoritative skill pipeline after its caller validates timing.
    /// It owns skill resource/config validation, target resolution, damage, and hit application.
    /// Every skill (basic attack included) is described by a SkillDefinition, so new skills are data.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterSkillCaster : MonoBehaviour
    {
        [SerializeField] private SkillDefinition skillDefinition;
        [SerializeField] private CharacterStats stats;
        [SerializeField] private CharacterVitals vitals;
        [SerializeField] private SkillVisualController visualController;
        [SerializeField] private Transform hitOrigin;
        [SerializeField, Min(1)] private int targetBufferCapacity = 16;

        private readonly List<CharacterVitals> _targets = new List<CharacterVitals>();
        private readonly List<Projectile> _projectiles = new List<Projectile>();
        private readonly List<Chain> _chains = new List<Chain>();
        private readonly List<SkillCastContext> _shapeCasts = new List<SkillCastContext>();
        private readonly List<PendingLaunch> _launches = new List<PendingLaunch>();
        private Collider2D[] _targetBuffer;
        private static readonly List<Collider2D> PreferredColliders = new List<Collider2D>();

        /// <summary>
        /// Server only: a turret fired a shot (skill, origin, direction). The owner of the caster replicates it so
        /// every client draws the shot the server actually fired.
        /// </summary>
        public event System.Action<SkillDefinition, Vector2, Vector2> TurretShotFired;

        /// <summary>Enemy selected by this player (from input); single-target hits prefer it when in range.</summary>
        public CharacterVitals PreferredTarget { get; set; }
        private PlayerController _playerController;
        private NetworkObject _networkObject;

        public SkillDefinition SkillDefinition => skillDefinition;
        public CharacterStats Stats => stats;
        public CharacterVitals Vitals => vitals;
        public float SkillDamage => stats != null && skillDefinition != null
            ? CharacterStatRules.GetSkillDamage(stats, skillDefinition.BaseDamage)
            : 0f;

        private void Awake()
        {
            CacheReferences();
            EnsureTargetBuffer();
        }

        /// <summary>Mana actually charged for <paramref name="skill"/> (zero while MatchConfig.FreeSkillMana is on).</summary>
        public static float GetManaCost(SkillDefinition skill)
        {
            if (skill == null || (MatchDirector.Config != null && MatchDirector.Config.FreeSkillMana))
                return 0f;

            return skill.ManaCost;
        }

        public bool TryCastAuthoritative(float criticalRoll, out SkillCastResult result)
        {
            return TryCastAuthoritative(skillDefinition, 1, criticalRoll, out result);
        }

        /// <summary>
        /// Validates mana and targets, then applies damage. Only the state authority may call this.
        /// Damage is always computed here from server stats; clients never send damage values.
        /// </summary>
        public bool TryCastAuthoritative(
            SkillDefinition skill,
            int skillLevel,
            float criticalRoll,
            out SkillCastResult result)
        {
            return TryCastAuthoritative(skill, skillLevel, criticalRoll, Vector2.zero, out result);
        }

        /// <param name="aim">Aim direction for aimable skills; zero uses the skill's default hit center.</param>
        public bool TryCastAuthoritative(
            SkillDefinition skill,
            int skillLevel,
            float criticalRoll,
            Vector2 aim,
            out SkillCastResult result)
        {
            CacheReferences();
            EnsureTargetBuffer();
            result = default;

            if (_networkObject != null && !_networkObject.HasStateAuthority)
                return false;

            if (skill == null || stats == null || vitals == null || vitals.IsDead)
                return false;

            ResolveTargets(skill, aim);
            if (skill.RequiresTarget && _targets.Count == 0)
                return false;

            if (!vitals.TrySpendMana(GetManaCost(skill)))
                return false;

            CharacterVitals firstTarget = null;
            DamageResult firstDamage = new DamageResult(0f, false);
            float levelMultiplier = skill.GetDamageMultiplierForLevel(skillLevel);
            Vector2 center = GetHitCenter(skill, aim);
            for (int index = 0; index < _targets.Count; index++)
            {
                CharacterVitals target = _targets[index];
                DamageResult damage = CalculateDamage(skill, target, criticalRoll, levelMultiplier);
                target.ApplyDamage(damage.Amount);
                ApplyEffects(skill, skill.TargetEffects, target, center);
                if (firstTarget == null)
                {
                    firstTarget = target;
                    firstDamage = damage;
                }
            }

            ApplyEffects(skill, skill.SelfEffects, vitals, center);
            result = new SkillCastResult(true, firstTarget, firstDamage);
            return true;
        }

        /// <summary>
        /// Spends mana and launches a piercing projectile along <paramref name="aim"/> from the shared
        /// orbit (pivot + aim x Orbit Radius), after Hit Delay when the skill has one (the aim is fixed at cast time).
        /// Damage happens in <see cref="TickProjectilesAuthoritative"/>.
        /// </summary>
        public bool TryLaunchProjectileAuthoritative(SkillDefinition skill, int skillLevel, Vector2 aim)
        {
            CacheReferences();
            EnsureTargetBuffer();

            if (_networkObject != null && !_networkObject.HasStateAuthority)
                return false;

            if (skill == null || !skill.IsProjectile || stats == null || vitals == null || vitals.IsDead)
                return false;

            if (!vitals.TrySpendMana(GetManaCost(skill)))
                return false;

            Vector2 direction = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector2.right;
            float levelMultiplier = skill.GetDamageMultiplierForLevel(skillLevel);
            if (skill.HitDelay > 0f)
            {
                _launches.Add(new PendingLaunch
                {
                    Skill = skill,
                    LevelMultiplier = levelMultiplier,
                    Direction = direction,
                    DelayLeft = skill.HitDelay
                });
                ApplyEffects(skill, skill.SelfEffects, vitals, GetOrbitPivot());
                return true;
            }

            Vector2 start = LaunchProjectile(skill, levelMultiplier, direction);
            ApplyEffects(skill, skill.SelfEffects, vitals, start);
            return true;
        }

        /// <returns>Where the projectile starts.</returns>
        private Vector2 LaunchProjectile(SkillDefinition skill, float levelMultiplier, Vector2 direction)
        {
            var projectile = new Projectile
            {
                Skill = skill,
                LevelMultiplier = levelMultiplier,
                Position = GetOrbitPivot() + direction * skill.OrbitRadius,
                Direction = direction,
                DistanceLeft = skill.ProjectileRange,
                Speed = skill.ProjectileSpeed,
                HitRadius = skill.HitRadius
            };
            _projectiles.Add(projectile);
            HitAlongPath(projectile);
            return projectile.Position;
        }

        /// <summary>
        /// Server, from <see cref="TurretShape"/>: fires one shot from the turret toward <paramref name="direction"/>
        /// and announces it through <see cref="TurretShotFired"/>.
        /// </summary>
        public void FireTurretShot(SkillCastContext context, Vector2 direction)
        {
            SkillDefinition skill = context.Skill;
            var projectile = new Projectile
            {
                Skill = skill,
                LevelMultiplier = context.LevelMultiplier,
                Position = context.HitCenter,
                Direction = direction,
                DistanceLeft = skill.TurretShotRange,
                Speed = skill.TurretShotSpeed,
                HitRadius = skill.TurretShotHitRadius
            };
            _projectiles.Add(projectile);
            TurretShotFired?.Invoke(skill, context.HitCenter, direction);
            HitAlongPath(projectile);
        }

        /// <summary>
        /// Spends mana and starts a chain of Chain Count explosions along <paramref name="aim"/>, one every
        /// Chain Interval. Positions are fixed at cast time; each explosion damages everything in Hit Radius.
        /// </summary>
        public bool TryLaunchChainAuthoritative(SkillDefinition skill, int skillLevel, Vector2 aim)
        {
            CacheReferences();
            EnsureTargetBuffer();

            if (_networkObject != null && !_networkObject.HasStateAuthority)
                return false;

            if (skill == null || !skill.IsChain || stats == null || vitals == null || vitals.IsDead)
                return false;

            if (!vitals.TrySpendMana(GetManaCost(skill)))
                return false;

            _chains.Add(new Chain
            {
                Skill = skill,
                LevelMultiplier = skill.GetDamageMultiplierForLevel(skillLevel),
                Origin = GetOrbitPivot(),
                Direction = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector2.right
            });
            ApplyEffects(skill, skill.SelfEffects, vitals, GetOrbitPivot());
            TickChains(0f);
            return true;
        }

        /// <summary>
        /// Skills with a Hit Shape (Cone, Line, Dash, Zone, Bounce, Self): checks the shape, spends mana, applies
        /// Self Effects, then hits now or after Hit Delay. Lasting shapes keep ticking in
        /// <see cref="TickProjectilesAuthoritative"/>.
        /// </summary>
        public bool TryCastShapeAuthoritative(SkillDefinition skill, int skillLevel, Vector2 aim)
        {
            CacheReferences();
            EnsureTargetBuffer();

            if (_networkObject != null && !_networkObject.HasStateAuthority)
                return false;

            if (skill == null || !skill.UsesHitShape || stats == null || vitals == null || vitals.IsDead)
                return false;

            ISkillHitShape shape = SkillHitShapes.Get(skill.HitShape);
            if (shape == null)
                return false;

            Vector2 direction = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector2.right;
            var context = new SkillCastContext
            {
                Caster = this,
                Skill = skill,
                LevelMultiplier = skill.GetDamageMultiplierForLevel(skillLevel),
                Aim = direction,
                Origin = GetOrbitPivot(),
                HitCenter = GetShapeHitCenter(skill, aim),
                DelayLeft = skill.HitDelay
            };

            if (context.DelayLeft <= 0f && !shape.CanBegin(context))
                return false;

            if (!vitals.TrySpendMana(GetManaCost(skill)))
                return false;

            ApplyEffects(skill, skill.SelfEffects, vitals, context.HitCenter);
            if (context.DelayLeft <= 0f)
            {
                context.Started = true;
                shape.Begin(context);
                if (shape.Tick(context, 0f))
                    return true;
            }

            _shapeCasts.Add(context);
            return true;
        }

        /// <summary>Hostiles (alive, other team) within <paramref name="radius"/> of <paramref name="center"/>.</summary>
        public void CollectTargets(SkillDefinition skill, Vector2 center, float radius, List<CharacterVitals> results)
        {
            EnsureTargetBuffer();
            SkillTargetResolver.ResolveAll(
                center,
                radius,
                skill.TargetLayers.value,
                transform.root,
                vitals,
                _targetBuffer,
                results,
                0);
            results.RemoveAll(target => target == null || target.IsDead || target.Object == null || !target.Object.IsValid);
        }

        /// <summary>Selected enemy when it is inside Hit Radius of <paramref name="center"/>, else the closest one.</summary>
        public CharacterVitals ResolveFirstTarget(SkillDefinition skill, Vector2 center)
        {
            EnsureTargetBuffer();
            if (CanHitPreferred(skill, center))
                return PreferredTarget;

            return SkillTargetResolver.ResolveClosest(
                center,
                skill.HitRadius,
                skill.TargetLayers.value,
                transform.root,
                vitals,
                _targetBuffer);
        }

        /// <summary>
        /// Direction toward the selected enemy (when within <paramref name="range"/>) or the closest hostile in
        /// range, measured from the skill pivot. Runs on every peer, so clients can aim their visuals the same way.
        /// </summary>
        public bool TryFindAutoAim(SkillDefinition skill, float range, out Vector2 direction)
        {
            CacheReferences();
            EnsureTargetBuffer();
            direction = Vector2.zero;
            if (skill == null || range <= 0f)
                return false;

            Vector2 pivot = GetOrbitPivot();
            CharacterVitals target = PreferredTarget;
            bool preferredInRange = target != null
                && target.Object != null
                && target.Object.IsValid
                && !target.IsDead
                && ((Vector2)target.transform.position - pivot).sqrMagnitude <= range * range;
            if (!preferredInRange)
            {
                target = SkillTargetResolver.ResolveClosest(
                    pivot,
                    range,
                    skill.TargetLayers.value,
                    transform.root,
                    vitals,
                    _targetBuffer);
            }

            if (target == null)
                return false;

            Vector2 offset = (Vector2)target.transform.position - pivot;
            direction = offset.sqrMagnitude > 0.0001f ? offset.normalized : Vector2.right;
            return true;
        }

        /// <summary>Damage plus Target Effects on each target (shapes call this for every hit).</summary>
        public void HitTargets(SkillCastContext context, IReadOnlyList<CharacterVitals> targets, Vector2 hitCenter)
        {
            for (int index = 0; index < targets.Count; index++)
            {
                CharacterVitals target = targets[index];
                if (target == null || target.IsDead)
                    continue;

                target.ApplyDamage(CalculateDamage(context.Skill, target, Random.value, context.LevelMultiplier).Amount);
                ApplyEffects(context.Skill, context.Skill.TargetEffects, target, hitCenter);
            }
        }

        /// <summary>The player's movement (dash), or null for casters without one.</summary>
        public PlayerMovement Movement => _playerController != null ? _playerController.Movement : null;

        /// <summary>World position of the caster's body (NetworkObject root).</summary>
        public Vector2 BodyPosition => _networkObject != null ? (Vector2)_networkObject.transform.position : (Vector2)transform.position;

        private void ApplyEffects(SkillDefinition skill, IReadOnlyList<StatusEffectSpec> effects, CharacterVitals receiver, Vector2 hitCenter)
        {
            if (effects == null || effects.Count == 0 || receiver == null)
                return;

            CharacterStatus status = CharacterStatus.Find(receiver);
            if (status == null)
                return;

            float power = CharacterStatRules.GetSkillDamage(stats, skill.BaseDamage);
            for (int index = 0; index < effects.Count; index++)
                status.ServerApply(effects[index], _networkObject, hitCenter, power);
        }

        private void TickShapeCasts(float deltaTime)
        {
            for (int index = _shapeCasts.Count - 1; index >= 0; index--)
            {
                SkillCastContext context = _shapeCasts[index];
                ISkillHitShape shape = SkillHitShapes.Get(context.Skill.HitShape);
                if (shape == null || vitals == null || vitals.IsDead)
                {
                    _shapeCasts.RemoveAt(index);
                    continue;
                }

                if (!context.Started)
                {
                    context.DelayLeft -= deltaTime;
                    if (context.DelayLeft > 0f)
                        continue;

                    // The shot leaves from where the caster is now (it may have moved during Hit Delay), along the
                    // cast-time aim. A ground-target spot stays where it was aimed.
                    if (!context.Skill.IsGroundTargeted)
                    {
                        context.Origin = GetOrbitPivot();
                        context.HitCenter = GetShapeHitCenter(context.Skill, context.Aim);
                    }

                    context.Started = true;
                    shape.Begin(context);
                    if (shape.Tick(context, 0f))
                        _shapeCasts.RemoveAt(index);
                    continue;
                }

                if (shape.Tick(context, deltaTime))
                    _shapeCasts.RemoveAt(index);
            }
        }

        /// <summary>Server: advances projectiles, explosion chains and hit shapes by one simulation step.</summary>
        public void TickProjectilesAuthoritative(float deltaTime)
        {
            TickChains(deltaTime);
            TickShapeCasts(deltaTime);
            TickLaunches(deltaTime);

            for (int index = _projectiles.Count - 1; index >= 0; index--)
            {
                Projectile projectile = _projectiles[index];
                float step = Mathf.Min(projectile.Speed * deltaTime, projectile.DistanceLeft);
                projectile.Position += projectile.Direction * step;
                projectile.DistanceLeft -= step;

                bool spent = HitAlongPath(projectile);
                if (spent || projectile.DistanceLeft <= 0f)
                    _projectiles.RemoveAt(index);
            }
        }

        /// <summary>Projectiles waiting for their Hit Delay; they are dropped when the caster dies meanwhile.</summary>
        private void TickLaunches(float deltaTime)
        {
            for (int index = _launches.Count - 1; index >= 0; index--)
            {
                PendingLaunch launch = _launches[index];
                if (vitals == null || vitals.IsDead)
                {
                    _launches.RemoveAt(index);
                    continue;
                }

                launch.DelayLeft -= deltaTime;
                if (launch.DelayLeft > 0f)
                    continue;

                _launches.RemoveAt(index);
                LaunchProjectile(launch.Skill, launch.LevelMultiplier, launch.Direction);
            }
        }

        private void TickChains(float deltaTime)
        {
            for (int index = _chains.Count - 1; index >= 0; index--)
            {
                Chain chain = _chains[index];
                SkillDefinition skill = chain.Skill;
                chain.Elapsed += deltaTime;
                while (chain.Detonated < skill.ChainCount && chain.Elapsed >= chain.Detonated * skill.ChainInterval)
                {
                    float distance = skill.ChainStartRadius + chain.Detonated * skill.ChainSpacing;
                    Detonate(skill, chain.Origin + chain.Direction * distance, chain.LevelMultiplier);
                    chain.Detonated++;
                }

                if (chain.Detonated >= skill.ChainCount)
                    _chains.RemoveAt(index);
            }
        }

        private void Detonate(SkillDefinition skill, Vector2 center, float levelMultiplier)
        {
            SkillTargetResolver.ResolveAll(
                center,
                skill.HitRadius,
                skill.TargetLayers.value,
                transform.root,
                vitals,
                _targetBuffer,
                _targets,
                skill.MaxTargets);

            for (int index = 0; index < _targets.Count; index++)
            {
                CharacterVitals target = _targets[index];
                target.ApplyDamage(CalculateDamage(skill, target, Random.value, levelMultiplier).Amount);
                ApplyEffects(skill, skill.TargetEffects, target, center);
            }
        }

        private Vector2 GetShapeHitCenter(SkillDefinition skill, Vector2 aim)
        {
            return skill.IsGroundTargeted || skill.Aimable ? GetHitCenter(skill, aim) : GetOrbitPivot() + skill.HitOffset;
        }

        /// <summary>World position the skill orbit is measured from (SkillPos's parent).</summary>
        private Vector2 GetOrbitPivot()
        {
            Transform skillPosition = _playerController != null ? _playerController.SkillPosition : null;
            Transform pivot = skillPosition != null && skillPosition.parent != null ? skillPosition.parent : transform;
            return pivot.position;
        }

        /// <returns>True once the projectile reached Max Targets (0 = pierces without limit).</returns>
        private bool HitAlongPath(Projectile projectile)
        {
            SkillDefinition skill = projectile.Skill;
            SkillTargetResolver.ResolveAll(
                projectile.Position,
                projectile.HitRadius,
                skill.TargetLayers.value,
                transform.root,
                vitals,
                _targetBuffer,
                _targets,
                0);

            for (int index = 0; index < _targets.Count; index++)
            {
                CharacterVitals target = _targets[index];
                if (projectile.Hit.Contains(target))
                    continue;

                DamageResult damage = CalculateDamage(skill, target, Random.value, projectile.LevelMultiplier);
                target.ApplyDamage(damage.Amount);
                ApplyEffects(skill, skill.TargetEffects, target, projectile.Position);
                projectile.Hit.Add(target);
                if (skill.MaxTargets > 0 && projectile.Hit.Count >= skill.MaxTargets)
                    return true;
            }

            return skill.MaxTargets > 0 && projectile.Hit.Count >= skill.MaxTargets;
        }

        private void OnDisable()
        {
            _projectiles.Clear();
            _chains.Clear();
            _shapeCasts.Clear();
            _launches.Clear();
        }

        private sealed class Chain
        {
            public SkillDefinition Skill;
            public float LevelMultiplier;
            public Vector2 Origin;
            public Vector2 Direction;
            public float Elapsed;
            public int Detonated;
        }

        private sealed class PendingLaunch
        {
            public SkillDefinition Skill;
            public float LevelMultiplier;
            public Vector2 Direction;
            public float DelayLeft;
        }

        private sealed class Projectile
        {
            public SkillDefinition Skill;
            public float LevelMultiplier;
            public Vector2 Position;
            public Vector2 Direction;
            public float DistanceLeft;
            public float Speed;
            public float HitRadius;
            public readonly HashSet<CharacterVitals> Hit = new HashSet<CharacterVitals>();
        }

        /// <summary>
        /// Cheap pre-check used by prediction and the basic attack: is there a hostile in range now?
        /// </summary>
        public bool HasTargetInRange(SkillDefinition skill)
        {
            CacheReferences();
            EnsureTargetBuffer();
            if (skill != null && CanHitPreferred(skill, GetHitCenter(skill, Vector2.zero)))
                return true;

            return skill != null && SkillTargetResolver.ResolveClosest(
                GetHitCenter(skill, Vector2.zero),
                skill.HitRadius,
                skill.TargetLayers.value,
                transform.root,
                vitals,
                _targetBuffer) != null;
        }

        public void SetSkillDefinition(SkillDefinition definition)
        {
            skillDefinition = definition;
        }

        private DamageResult CalculateDamage(
            SkillDefinition skill,
            CharacterVitals target,
            float criticalRoll,
            float levelMultiplier)
        {
            DamageResult damage = skill.DamageSource == SkillDamageSource.AttackPower
                ? CombatDamageCalculator.CalculateBasicAttack(stats, target.Stats, criticalRoll)
                : CombatDamageCalculator.CalculateSkill(stats, target.Stats, skill.BaseDamage, criticalRoll);

            float multiplier = levelMultiplier;
            if (skill.DamageSource == SkillDamageSource.AttackPower)
                multiplier *= skill.AttackPowerMultiplier;

            return new DamageResult(damage.Amount * multiplier, damage.IsCritical);
        }

        private void ResolveTargets(SkillDefinition skill, Vector2 aim)
        {
            _targets.Clear();
            Vector2 center = GetHitCenter(skill, aim);
            if (skill.Targeting == SkillTargeting.AllInRadius)
            {
                SkillTargetResolver.ResolveAll(
                    center,
                    skill.HitRadius,
                    skill.TargetLayers.value,
                    transform.root,
                    vitals,
                    _targetBuffer,
                    _targets,
                    skill.MaxTargets);
                return;
            }

            if (CanHitPreferred(skill, center))
            {
                _targets.Add(PreferredTarget);
                return;
            }

            CharacterVitals closest = SkillTargetResolver.ResolveClosest(
                center,
                skill.HitRadius,
                skill.TargetLayers.value,
                transform.root,
                vitals,
                _targetBuffer);
            if (closest != null)
                _targets.Add(closest);
        }

        /// <summary>Single-target hits prefer the enemy the player selected while it is inside the hit circle.</summary>
        private bool CanHitPreferred(SkillDefinition skill, Vector2 center)
        {
            CharacterVitals preferred = PreferredTarget;
            float sqrDistance = float.PositiveInfinity;
            bool exists = false;
            if (preferred != null && preferred.Object != null && preferred.Object.IsValid)
            {
                // Enemy colliders live on child objects; use the ones the skill can target.
                preferred.Object.transform.GetComponentsInChildren(false, PreferredColliders);
                foreach (Collider2D body in PreferredColliders)
                {
                    if (!body.enabled || (skill.TargetLayers.value & (1 << body.gameObject.layer)) == 0)
                        continue;

                    exists = true;
                    sqrDistance = Mathf.Min(sqrDistance, (body.ClosestPoint(center) - center).sqrMagnitude);
                }

                PreferredColliders.Clear();
            }

            return AttackTargetRules.CanUseSelected(
                exists,
                exists && !preferred.IsDead,
                exists && SkillTargetResolver.IsHostile(vitals, preferred),
                sqrDistance,
                skill.HitRadius);
        }

        private Vector2 GetHitCenter(SkillDefinition skill, Vector2 aim)
        {
            if (skill.IsGroundTargeted)
                return GetOrbitPivot() + skill.GetGroundTargetOffset(aim) + skill.HitOffset;

            Transform skillPosition = _playerController != null ? _playerController.SkillPosition : null;
            if (skill.Aimable && aim.sqrMagnitude > 0.0001f)
            {
                // SkillPos orbits its parent with the aim, so the parent is the stable pivot.
                Transform pivot = skillPosition != null && skillPosition.parent != null
                    ? skillPosition.parent
                    : transform;
                return (Vector2)pivot.position + aim.normalized * skill.AimHitDistance + skill.HitOffset;
            }

            Transform origin = hitOrigin != null
                ? hitOrigin
                : skillPosition != null
                    ? skillPosition
                    : transform;

            return origin.position + (Vector3)skill.HitOffset;
        }

        private void CacheReferences()
        {
            if (_networkObject == null)
                _networkObject = GetComponentInParent<NetworkObject>();

            if (_playerController == null)
                _playerController = GetComponentInParent<PlayerController>();

            if (stats == null)
                stats = _playerController != null
                    ? _playerController.Stats
                    : GetComponentInChildren<CharacterStats>(true);
            if (vitals == null)
                vitals = _playerController != null
                    ? _playerController.Vitals
                    : GetComponentInChildren<CharacterVitals>(true);
            if (visualController == null && _playerController != null)
                visualController = _playerController.SkillVisuals;
            if (skillDefinition == null && visualController != null)
                skillDefinition = visualController.ConfiguredSkill;
        }

        private void EnsureTargetBuffer()
        {
            if (_targetBuffer == null)
                _targetBuffer = new Collider2D[Mathf.Max(1, targetBufferCapacity)];
        }
    }
}
