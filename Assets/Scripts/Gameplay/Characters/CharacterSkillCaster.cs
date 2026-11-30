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
        private readonly List<CharacterVitals> _turretTargets = new List<CharacterVitals>();
        private readonly List<PendingSummon> _summons = new List<PendingSummon>();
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
                DealDamage(target, damage);
                ApplyEffects(skill, skill.TargetEffects, target, center);
                if (firstTarget == null)
                {
                    firstTarget = target;
                    firstDamage = damage;
                }
            }

            ApplySelfEffects(skill, center);
            if (skill.SummonPrefab != null)
            {
                // The summon lands at the release frame (Hit Delay), on the spot aimed at cast time.
                // Pieces line up across the aim (or on a curve around the caster), centered on the spot.
                Vector2 pivot = skill.IsGroundTargeted ? GetGroundPivot() : GetOrbitPivot();
                int count = skill.GetSummonCount(skillLevel);
                for (int index = 0; index < count; index++)
                {
                    skill.GetSummonPiecePose(pivot, center, aim, index, count, out Vector2 position, out float angle);
                    if (skill.HitDelay > 0f)
                        _summons.Add(new PendingSummon { Skill = skill, LevelMultiplier = levelMultiplier, Position = position, Angle = angle, DelayLeft = skill.HitDelay });
                    else
                        SpawnSummon(skill, levelMultiplier, position, angle);
                }
            }
            result = new SkillCastResult(true, firstTarget, firstDamage);
            return true;
        }

        /// <summary>
        /// Server: leaves the skill's summon on <paramref name="position"/>, owned by this caster's player. A summon with a
        /// Turret Shot Prefab shoots for this caster (see <see cref="TryFireTurretShot"/>).
        /// </summary>
        private void SpawnSummon(SkillDefinition skill, float levelMultiplier, Vector2 position, float angle)
        {
            NetworkRunner runner = _networkObject != null ? _networkObject.Runner : null;
            if (runner == null)
                return;

            float lifetime = skill.SummonDuration;
            runner.Spawn(skill.SummonPrefab, position, Quaternion.Euler(0f, 0f, angle), _networkObject.InputAuthority,
                (_, created) => created.GetComponent<Summon>()?.ServerInitialize(position, angle, lifetime, this, skill, levelMultiplier));
        }

        /// <summary>Summons waiting for Hit Delay; dropped when the caster dies meanwhile.</summary>
        private void TickSummons(float deltaTime)
        {
            for (int index = _summons.Count - 1; index >= 0; index--)
            {
                PendingSummon summon = _summons[index];
                if (vitals == null || vitals.IsDead)
                {
                    _summons.RemoveAt(index);
                    continue;
                }

                summon.DelayLeft -= deltaTime;
                if (summon.DelayLeft > 0f)
                    continue;

                _summons.RemoveAt(index);
                SpawnSummon(summon.Skill, summon.LevelMultiplier, summon.Position, summon.Angle);
            }
        }

        /// <summary>
        /// Spends mana and launches Projectile Count piercing projectiles along <paramref name="aim"/> from the shared
        /// orbit (pivot + aim x Orbit Radius). Damage happens in <see cref="TickProjectilesAuthoritative"/>.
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

            Vector2 aimDirection = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector2.right;
            ApplySelfEffects(skill, GetOrbitPivot() + aimDirection * skill.OrbitRadius);
            // Projectile Count > 1 fans them evenly around the aim; each one hits on its own.
            for (int index = 0; index < skill.ProjectileCount; index++)
            {
                Vector2 direction = Quaternion.Euler(0f, 0f, skill.GetProjectileAngleOffset(index)) * aimDirection;
                var projectile = new Projectile
                {
                    Skill = skill,
                    LevelMultiplier = skill.GetDamageMultiplierForLevel(skillLevel),
                    Position = GetOrbitPivot() + direction * skill.OrbitRadius,
                    Direction = direction,
                    DistanceLeft = skill.ProjectileRange,
                    Speed = skill.ProjectileSpeed,
                    HitRadius = skill.HitRadius,
                    ReleaseLeft = skill.ReleaseDelay
                };
                _projectiles.Add(projectile);
                if (projectile.ReleaseLeft <= 0f)
                    HitAlongPath(projectile);
            }

            return true;
        }

        /// <summary>
        /// Server, from a turret summon (<see cref="Network.Photon.Summon"/>): shoots the closest hostile within Turret Range of
        /// <paramref name="origin"/> and announces the shot through <see cref="TurretShotFired"/> so every peer draws it.
        /// </summary>
        /// <returns>False when nobody is in range (nothing fired).</returns>
        public bool TryFireTurretShot(SkillDefinition skill, float levelMultiplier, Vector2 origin)
        {
            CacheReferences();
            EnsureTargetBuffer();
            if (skill == null || vitals == null || (_networkObject != null && !_networkObject.HasStateAuthority))
                return false;

            CollectTargets(skill, origin, skill.TurretRange, _turretTargets);
            CharacterVitals closest = null;
            float bestSqrDistance = float.PositiveInfinity;
            foreach (CharacterVitals target in _turretTargets)
            {
                float sqrDistance = ((Vector2)target.transform.position - origin).sqrMagnitude;
                if (sqrDistance < bestSqrDistance)
                {
                    bestSqrDistance = sqrDistance;
                    closest = target;
                }
            }

            if (closest == null)
                return false;

            Vector2 offset = (Vector2)closest.transform.position - origin;
            Vector2 direction = offset.sqrMagnitude > 0.0001f ? offset.normalized : Vector2.right;
            var projectile = new Projectile
            {
                Skill = skill,
                LevelMultiplier = levelMultiplier,
                Position = origin,
                Direction = direction,
                DistanceLeft = skill.TurretShotRange,
                Speed = skill.TurretShotSpeed,
                HitRadius = skill.TurretShotHitRadius
            };
            _projectiles.Add(projectile);
            TurretShotFired?.Invoke(skill, origin, direction);
            HitAlongPath(projectile);
            return true;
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
            ApplySelfEffects(skill, GetOrbitPivot());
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

            ApplySelfEffects(skill, context.HitCenter);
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

                DamageResult damage = CalculateDamage(context.Skill, target, Random.value, context.LevelMultiplier);
                DealDamage(target, damage);
                ApplyEffects(context.Skill, context.Skill.TargetEffects, target, hitCenter);
            }
        }

        /// <summary>The player's movement (dash), or null for casters without one.</summary>
        public PlayerMovement Movement => _playerController != null ? _playerController.Movement : null;

        /// <summary>World position of the caster's body (NetworkObject root).</summary>
        public Vector2 BodyPosition => _networkObject != null ? (Vector2)_networkObject.transform.position : (Vector2)transform.position;

        /// <summary>Self Effects on the caster and, with Ally Radius, on every living allied player that close to it.</summary>
        private void ApplySelfEffects(SkillDefinition skill, Vector2 hitCenter)
        {
            ApplyEffects(skill, skill.SelfEffects, vitals, hitCenter);
            float radius = skill.AllyRadius;
            if (radius <= 0f || skill.SelfEffects.Count == 0)
                return;

            Vector2 origin = BodyPosition;
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                CharacterVitals ally = player != null && player.Controller != null ? player.Controller.Vitals : null;
                if (ally == null || ally == vitals || ally.IsDead || SkillTargetResolver.IsHostile(vitals, ally))
                    continue;

                if (((Vector2)ally.transform.position - origin).sqrMagnitude <= radius * radius)
                    ApplyEffects(skill, skill.SelfEffects, ally, hitCenter);
            }
        }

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
            TickSummons(deltaTime);

            for (int index = _projectiles.Count - 1; index >= 0; index--)
            {
                Projectile projectile = _projectiles[index];
                if (projectile.ReleaseLeft > 0f)
                {
                    // Still on the bow: it leaves from where the caster stands at the release frame.
                    projectile.ReleaseLeft -= deltaTime;
                    if (projectile.ReleaseLeft > 0f)
                        continue;

                    if (vitals == null || vitals.IsDead)
                    {
                        _projectiles.RemoveAt(index);
                        continue;
                    }

                    projectile.Position = GetOrbitPivot() + projectile.Direction * projectile.Skill.OrbitRadius;
                    if (HitAlongPath(projectile))
                        _projectiles.RemoveAt(index);
                    continue;
                }

                float step = Mathf.Min(projectile.Speed * deltaTime, projectile.DistanceLeft);
                projectile.Position += projectile.Direction * step;
                projectile.DistanceLeft -= step;

                bool spent = HitAlongPath(projectile);
                if (spent || projectile.DistanceLeft <= 0f)
                    _projectiles.RemoveAt(index);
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
                    Detonate(skill, chain.Origin + chain.Direction * distance, chain.Direction, chain.LevelMultiplier);
                    chain.Detonated++;
                }

                if (chain.Detonated >= skill.ChainCount)
                    _chains.RemoveAt(index);
            }
        }

        private void Detonate(SkillDefinition skill, Vector2 center, Vector2 direction, float levelMultiplier)
        {
            bool fan = skill.ChainConeAngle < 360f;
            SkillTargetResolver.ResolveAll(
                center,
                skill.HitRadius,
                skill.TargetLayers.value,
                transform.root,
                vitals,
                _targetBuffer,
                _targets,
                fan ? 0 : skill.MaxTargets);

            if (fan)
            {
                // Fan facing the aim with its apex on the explosion (Chain Cone Angle), like a fan aim indicator.
                _targets.RemoveAll(target => !SkillShapeRules.IsInCone(
                    center, direction, target.transform.position, skill.HitRadius, skill.ChainConeAngle));
                if (skill.MaxTargets > 0 && _targets.Count > skill.MaxTargets)
                    _targets.RemoveRange(skill.MaxTargets, _targets.Count - skill.MaxTargets);
            }

            for (int index = 0; index < _targets.Count; index++)
            {
                CharacterVitals target = _targets[index];
                DamageResult damage = CalculateDamage(skill, target, Random.value, levelMultiplier);
                DealDamage(target, damage);
                ApplyEffects(skill, skill.TargetEffects, target, center);
            }
        }

        private Vector2 GetShapeHitCenter(SkillDefinition skill, Vector2 aim)
        {
            return skill.IsGroundTargeted || skill.Aimable ? GetHitCenter(skill, aim) : GetOrbitPivot() + skill.HitOffset;
        }

        /// <summary>
        /// World position aimed skills are measured from: the orbit center the aim indicator is drawn from
        /// (SkillPos's parent + SkillVisualController.OrbitCenterLocal).
        /// </summary>
        private Vector2 GetOrbitPivot()
        {
            Transform skillPosition = _playerController != null ? _playerController.SkillPosition : null;
            if (skillPosition == null || skillPosition.parent == null)
                return transform.position;

            Vector2 center = visualController != null ? visualController.OrbitCenterLocal : Vector2.zero;
            return skillPosition.parent.TransformPoint(center);
        }

        /// <summary>Ground-target spots are offset from SkillPos's parent itself, like the range indicator.</summary>
        private Vector2 GetGroundPivot()
        {
            Transform skillPosition = _playerController != null ? _playerController.SkillPosition : null;
            return skillPosition != null && skillPosition.parent != null ? skillPosition.parent.position : transform.position;
        }

        /// <summary>World orbit center (moves with the body, e.g. during a dash).</summary>
        public Vector2 OrbitPivot
        {
            get
            {
                CacheReferences();
                return GetOrbitPivot();
            }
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
                DealDamage(target, damage);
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
            _summons.Clear();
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

        private sealed class PendingSummon
        {
            public SkillDefinition Skill;
            public float LevelMultiplier;
            public Vector2 Position;
            public float Angle;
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
            /// <summary>Seconds until it leaves the bow (Release Delay); it neither moves nor hits before.</summary>
            public float ReleaseLeft;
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

        /// <summary>Applies the hit, then life steal heals the caster by a share of the health actually taken.</summary>
        private void DealDamage(CharacterVitals target, DamageResult damage)
        {
            bool wasAlive = !target.IsDead;
            float dealt = target.ApplyDamage(damage.Amount, damage.IsCritical);
            float lifeSteal = stats != null ? CharacterStatRules.GetLifeSteal(stats) : 0f;
            float healed = 0f;
            if (dealt > 0f && lifeSteal > 0f && vitals != null && vitals != target)
                healed = vitals.HealVisible(dealt * lifeSteal);

            // Match summary (server only: dealt is 0 elsewhere). Only a player's hits on non-players count.
            if (dealt <= 0f)
                return;

            PlayerProgression owner = _summaryOwnerResolved ? _summaryOwner : ResolveSummaryOwner();
            if (owner == null || PlayerProgression.FindOwner(target) != null)
                return;

            owner.ServerRecordDamage(dealt, wasAlive && target.IsDead);
            owner.ServerRecordHealing(healed);
        }

        private PlayerProgression _summaryOwner;
        private bool _summaryOwnerResolved;

        /// <summary>The player character this caster belongs to; enemies have none. Resolved once.</summary>
        private PlayerProgression ResolveSummaryOwner()
        {
            _summaryOwner = PlayerProgression.FindOwner(this);
            _summaryOwnerResolved = _summaryOwner != null;
            return _summaryOwner;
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
            if (skill.HitShape == SkillHitShape.Cone || skill.HitShape == SkillHitShape.Line)
            {
                // Channel ticks of a fan / strip skill (e.g. a flamethrower) hit the same shape as the first tick,
                // turned toward the current aim.
                Vector2 origin = GetOrbitPivot();
                Vector2 direction = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector2.right;
                bool cone = skill.HitShape == SkillHitShape.Cone;
                float reach = cone ? skill.HitRadius : skill.LineLength + skill.LineWidth;
                CollectTargets(skill, origin, reach, _targets);
                _targets.RemoveAll(target => cone
                    ? !SkillShapeRules.IsInCone(origin, direction, target.transform.position, skill.HitRadius, skill.ConeAngle)
                    : !SkillShapeRules.IsInLine(origin, direction, target.transform.position, skill.LineLength, skill.LineWidth));
                return;
            }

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
                return GetGroundPivot() + skill.GetGroundTargetOffset(aim) + skill.HitOffset;

            Transform skillPosition = _playerController != null ? _playerController.SkillPosition : null;
            // SkillPos orbits with the aim, so the orbit center is the stable pivot.
            if (skill.Aimable && aim.sqrMagnitude > 0.0001f)
                return GetOrbitPivot() + aim.normalized * skill.AimHitDistance + skill.HitOffset;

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
