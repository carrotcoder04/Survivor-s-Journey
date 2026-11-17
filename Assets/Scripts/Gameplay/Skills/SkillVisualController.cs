using System.Collections.Generic;
using Gameplay.Combat;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Plays and pools visual skill prefabs. One active visual is supported per player
    /// for now; the pool is already keyed by skill so it can grow with the skill system.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SkillVisualController : MonoBehaviour
    {
        [SerializeField] private SkillDefinition skillDefinition;
        [SerializeField] private Transform skillPosition;
        [SerializeField] private Transform effectContainer;
        [SerializeField, Min(1)] private int initialPoolSize = 1;

        [Header("Aim orbit (SkillPos parent space)")]
        [Tooltip("Off: center = (0, SkillPos.y), radius = |SkillPos.x|, so the authored right-facing pose is angle 0.")]
        [SerializeField] private bool useCustomOrbit;
        [SerializeField] private Vector2 orbitCenter;
        [SerializeField, Min(0f)] private float orbitRadius = 0.17f;

        private readonly Dictionary<SkillDefinition, List<PooledVisual>> _pool = new();
        private readonly List<FlyingVisual> _projectiles = new();
        private readonly List<PendingChain> _chains = new();
        private readonly List<DelayedVisual> _delayed = new();
        private readonly List<PendingRelease> _releases = new();
        private readonly Dictionary<GameObject, List<PooledVisual>> _prefabPool = new();
        private readonly Dictionary<GameObject, GameObject> _aimIndicators = new();
        // Extra copies of the aim indicator for summon skills with several pieces (one per piece after the first).
        private readonly List<GameObject> _rowIndicators = new();
        private GameObject _rowIndicatorPrefab;
        private PooledVisual _activeVisual;
        private GameObject _shownAimIndicator;
        private GameObject _shownRangeIndicator;
        private Vector2 _aim;
        private Vector3 _skillPositionBaseLocalPosition;
        private Quaternion _skillPositionBaseLocalRotation;
        private bool _hasSkillPositionBasePosition;
        private Vector2 _orbitCenter;
        private float _orbitRadius;
        private float _orbitAngle;

        public SkillDefinition ConfiguredSkill => skillDefinition;

        /// <summary>
        /// Orbit center in SkillPos's parent space: aim indicators are drawn from here, so skill hits are measured
        /// from here too. Read from the serialized setup, so it also works on the server (this component is off there).
        /// </summary>
        public Vector2 OrbitCenterLocal
        {
            get
            {
                if (useCustomOrbit)
                    return orbitCenter;

                float y = _hasSkillPositionBasePosition
                    ? _skillPositionBaseLocalPosition.y
                    : skillPosition != null ? skillPosition.localPosition.y : 0f;
                return new Vector2(0f, y);
            }
        }

        private void Awake()
        {
            if (DedicatedServerLaunchOptions.IsDedicatedServerProcess)
            {
                enabled = false;
                return;
            }

            var playerController = GetComponentInParent<PlayerController>();

            if (skillPosition == null && playerController != null)
                skillPosition = playerController.SkillPosition;
            if (skillPosition == null)
                skillPosition = transform.Find("SkillPos");

            if (skillPosition != null)
            {
                // Author SkillPos for the character's default/right-facing direction.
                // At runtime it only travels around the orbit circle (never mirrored).
                _skillPositionBaseLocalPosition = skillPosition.localPosition;
                _skillPositionBaseLocalRotation = skillPosition.localRotation;
                _hasSkillPositionBasePosition = true;
                ResolveOrbit(_skillPositionBaseLocalPosition, out _orbitCenter, out _orbitRadius);
            }

            if (effectContainer == null)
            {
                var containerObject = new GameObject("SkillEffects");
                effectContainer = containerObject.transform;
                effectContainer.SetParent(transform, false);
            }

            WarmPool();
        }

        private void Update()
        {
            UpdateChains();
            UpdateDelayed();
            UpdateReleases();

            for (int index = _projectiles.Count - 1; index >= 0; index--)
            {
                FlyingVisual projectile = _projectiles[index];
                if (projectile.Visual.GameObject == null)
                {
                    _projectiles.RemoveAt(index);
                    continue;
                }

                if (Time.time >= projectile.EndTime)
                {
                    StopProjectile(index);
                    continue;
                }

                projectile.Visual.GameObject.transform.position += projectile.Velocity * Time.deltaTime;
            }
        }

        private void OnDisable()
        {
            StopAllSkillVisuals();
        }

        private void OnDestroy()
        {
            StopAllSkillVisuals();
        }

        public bool PlayConfiguredSkill(bool facingLeft)
        {
            return Play(skillDefinition, facingLeft);
        }

        public bool Play(SkillDefinition definition, bool facingLeft)
        {
            if (definition == null || definition.VisualPrefab == null)
                return false;

            // Hit Delay: the optional warning marks the spot first, the skill's own visual follows when the hit lands.
            // Projectiles wait for Release Delay on their own (PlayNow).
            if (definition.HitDelay > 0f && definition.UsesHitShape)
                return PlayWithWarning(definition, facingLeft);

            return PlayNow(definition, facingLeft);
        }

        private bool PlayNow(SkillDefinition definition, bool facingLeft)
        {
            // Projectiles fly on their own and keep the current aim, so they neither stop the
            // active visual nor reset SkillPos to the facing pose.
            if (definition.IsProjectile && definition.ReleaseDelay > 0f)
            {
                // Keeps the cast-time aim: the aim resets to the facing once a basic attack's cast is presented.
                _releases.Add(new PendingRelease(definition, facingLeft, _orbitAngle, Time.time + definition.ReleaseDelay));
                return true;
            }
            if (definition.IsProjectile)
                return PlayProjectile(definition, facingLeft, _orbitAngle);
            if (definition.IsChain)
                return PlayChain(definition);
            if (definition.IsGroundTargeted && CanOrbit)
                return PlayGroundTarget(definition);
            if (definition.HitShape == SkillHitShape.Dash)
                return PlayDashTrail(definition);
            if (definition.HitShape == SkillHitShape.Zone && !definition.Channeled)
                return PlayZone(definition, facingLeft);

            StopSkillVisual();
            SetFacing(facingLeft);

            var anchor = ResolveAnchor(definition.Anchor);
            var visual = GetAvailableVisual(definition);
            var visualTransform = visual.GameObject.transform;

            if (definition.Space == SkillVisualSpace.FollowAnchor)
            {
                visualTransform.SetParent(anchor, false);
                visualTransform.localPosition = definition.LocalPosition;
                visualTransform.localRotation = GetVisualLocalRotation(
                    definition,
                    facingLeft,
                    anchor == skillPosition);
            }
            else
            {
                Vector3 worldPosition = anchor.TransformPoint(definition.LocalPosition);
                Quaternion worldRotation = anchor.rotation * GetVisualLocalRotation(
                    definition,
                    facingLeft,
                    anchor == skillPosition);
                visualTransform.SetParent(null, true);
                visualTransform.SetPositionAndRotation(worldPosition, worldRotation);
            }

            visual.Play();
            _activeVisual = visual;
            return true;
        }

        /// <summary>Projectile Count visuals fanned around <paramref name="angle"/>, matching the server's directions.</summary>
        private bool PlayProjectile(SkillDefinition definition, bool facingLeft, float angle)
        {
            for (int index = 0; index < definition.ProjectileCount; index++)
                LaunchProjectile(definition, facingLeft, angle + definition.GetProjectileAngleOffset(index));
            return true;
        }

        private void LaunchProjectile(SkillDefinition definition, bool facingLeft, float angle)
        {
            Vector3 worldPosition;
            Quaternion worldRotation;
            Vector3 forward;
            if (definition.Anchor == SkillVisualAnchor.SkillPosition && CanOrbit)
            {
                float radius = definition.OrbitRadius > 0f ? definition.OrbitRadius : _orbitRadius;
                GetOrbitPose(angle, radius, out worldPosition, out Quaternion turn);
                worldRotation = turn * _skillPositionBaseLocalRotation * Quaternion.Euler(definition.LocalEulerAngles);
                worldPosition += worldRotation * definition.LocalPosition;
                forward = turn * Vector3.right;
            }
            else
            {
                worldPosition = transform.TransformPoint(definition.LocalPosition);
                worldRotation = transform.rotation * GetVisualLocalRotation(definition, facingLeft, false);
                forward = facingLeft ? Vector3.left : Vector3.right;
            }

            PooledVisual visual = GetAvailableVisual(definition);
            Transform visualTransform = visual.GameObject.transform;
            visualTransform.SetParent(null, true);
            visualTransform.SetPositionAndRotation(worldPosition, worldRotation);
            visual.Play();

            _projectiles.Add(new FlyingVisual(
                visual,
                forward * definition.ProjectileSpeed,
                Time.time + definition.ProjectileLifetime));
        }

        /// <summary>
        /// Starts a chain of explosions along the current aim. Positions are fixed in the world at cast
        /// time (they do not follow the player); each explosion stops itself when its particles finish.
        /// </summary>
        /// <summary>
        /// Zone around the caster (e.g. a quake, a burst): the server keeps hitting on the cast spot for Zone Duration
        /// after the cast animation ends, so the visual stays there in the world for Zone Duration (a one-shot burst: its
        /// own lifetime) instead of stopping with the cast.
        /// </summary>
        private bool PlayZone(SkillDefinition definition, bool facingLeft)
        {
            SetFacing(facingLeft);
            Transform anchor = ResolveAnchor(definition.Anchor);
            PooledVisual visual = GetAvailableVisual(definition);
            Vector3 position = anchor.TransformPoint(definition.LocalPosition);
            Quaternion rotation = anchor.rotation * GetVisualLocalRotation(definition, facingLeft, anchor == skillPosition);
            visual.GameObject.transform.SetParent(null, true);
            visual.GameObject.transform.SetPositionAndRotation(position, rotation);
            visual.Play();

            // A lasting zone shows exactly while it hits (some prefabs carry emitters far longer than the zone);
            // a one-shot burst plays its own length. Visual Duration overrides both.
            bool lasting = definition.ZoneDuration > definition.ZoneTickInterval;
            float duration = definition.VisualDuration > 0f ? definition.VisualDuration
                : lasting ? definition.ZoneDuration
                : visual.Lifetime;
            _projectiles.Add(new FlyingVisual(visual, Vector3.zero, Time.time + duration));
            return true;
        }

        private bool PlayChain(SkillDefinition definition)
        {
            if (!CanOrbit)
                return false;

            GetOrbitPose(_orbitAngle, 0f, out Vector3 origin, out Quaternion turn);
            _chains.Add(new PendingChain(definition, origin, turn, Time.time));
            UpdateChains();
            return true;
        }

        /// <summary>
        /// Drops the visual on the aimed spot (same point as the server hit). It stays fixed in the world, keeps the
        /// prefab's own orientation (plus Local Euler Angles) and lives for Visual Duration, not the cast.
        /// </summary>
        private bool PlayGroundTarget(SkillDefinition definition)
        {
            return PlayGroundTargetAt(definition, GroundSpot(definition));
        }

        private bool PlayGroundTargetAt(SkillDefinition definition, Vector3 position)
        {
            PooledVisual visual = GetAvailableVisual(definition);
            visual.GameObject.transform.SetParent(null, true);
            visual.GameObject.transform.SetPositionAndRotation(position, Quaternion.Euler(definition.LocalEulerAngles));
            visual.Play();

            float duration = definition.VisualDuration > 0f ? definition.VisualDuration : visual.Lifetime;
            // A zone stays for as long as it keeps hitting.
            if (definition.HitShape == SkillHitShape.Zone)
                duration = Mathf.Max(duration, definition.ZoneDuration);
            _projectiles.Add(new FlyingVisual(visual, Vector3.zero, Time.time + duration));
            return true;
        }

        /// <summary>
        /// Dash: the visual stays in the world over the dash path (centered on it, turned along the cast-time aim)
        /// instead of following the player, so it is left behind as the trail. Local Position is along the aim.
        /// </summary>
        private bool PlayDashTrail(SkillDefinition definition)
        {
            Quaternion turn = Quaternion.Euler(0f, 0f, _orbitAngle);
            Vector3 center = transform.position + turn * (Vector3.right * definition.DashDistance * 0.5f + definition.LocalPosition);

            PooledVisual visual = GetAvailableVisual(definition);
            visual.GameObject.transform.SetParent(null, true);
            visual.GameObject.transform.SetPositionAndRotation(center, turn * Quaternion.Euler(definition.LocalEulerAngles));
            visual.Play();

            float duration = definition.VisualDuration > 0f ? definition.VisualDuration : visual.Lifetime;
            _projectiles.Add(new FlyingVisual(visual, Vector3.zero, Time.time + duration));
            return true;
        }

        private Vector3 GroundSpot(SkillDefinition definition)
        {
            return GroundTargetCenter + (Vector3)definition.GetGroundTargetOffset(_aim) + definition.LocalPosition;
        }

        /// <summary>
        /// Shows the Warning Prefab (when set) on the spot for Hit Delay, then plays the skill's visual. Ground-targeted skills
        /// keep the spot chosen at cast time, like the server hit.
        /// </summary>
        private bool PlayWithWarning(SkillDefinition definition, bool facingLeft)
        {
            bool ground = definition.IsGroundTargeted && CanOrbit;
            Vector3 spot;
            Quaternion rotation;
            if (ground)
            {
                spot = GroundSpot(definition);
                rotation = Quaternion.Euler(definition.LocalEulerAngles);
            }
            else
            {
                // Pose for the warning only; the skill's own visual takes its pose from the anchor when it plays.
                Transform anchor = ResolveAnchor(definition.Anchor);
                spot = anchor.TransformPoint(definition.LocalPosition);
                rotation = anchor.rotation * GetVisualLocalRotation(definition, facingLeft, anchor == skillPosition);
            }

            // A line's warning lies along the aim; an area's warning keeps its own orientation.
            Quaternion warningRotation = definition.HitShape == SkillHitShape.Line
                ? Quaternion.Euler(0f, 0f, SkillShapeRules.AimAngle(_aim.sqrMagnitude > 0.0001f ? _aim : FacingAim))
                : Quaternion.identity;
            if (definition.WarningPrefab != null)
            {
                PooledVisual warning = GetPrefabVisual(definition.WarningPrefab);
                warning.GameObject.transform.SetParent(null, true);
                warning.GameObject.transform.SetPositionAndRotation(spot, warningRotation);
                // A non-ground warning moves with the caster, like the shot that follows it.
                if (!ground)
                    warning.GameObject.transform.SetParent(ResolveAnchor(definition.Anchor), true);
                warning.Play();
                _projectiles.Add(new FlyingVisual(warning, Vector3.zero, Time.time + definition.HitDelay));
            }

            _delayed.Add(ground
                ? new DelayedVisual(definition, true, spot, rotation, Time.time + definition.HitDelay)
                : DelayedVisual.FollowingCaster(definition, facingLeft, Time.time + definition.HitDelay));
            return true;
        }

        /// <summary>Unit aim of the current facing (orbit angle 0 = right, 180 = left).</summary>
        private Vector2 FacingAim => new Vector2(Mathf.Cos(_orbitAngle * Mathf.Deg2Rad), Mathf.Sin(_orbitAngle * Mathf.Deg2Rad));

        /// <summary>
        /// Plays a delayed (non-ground) visual detached at its cast-time pose for its own lifetime, so neither the
        /// end of the cast presentation nor another skill's visual cuts it off.
        /// </summary>
        private void PlayDetached(SkillDefinition definition, Vector3 position, Quaternion rotation)
        {
            PooledVisual visual = GetAvailableVisual(definition);
            visual.GameObject.transform.SetParent(null, true);
            visual.GameObject.transform.SetPositionAndRotation(position, rotation);
            visual.Play();

            float duration = definition.VisualDuration > 0f ? definition.VisualDuration : visual.Lifetime;
            _projectiles.Add(new FlyingVisual(visual, Vector3.zero, Time.time + duration));
        }

        /// <summary>
        /// Plays a delayed (non-ground) visual from where its anchor is now, like the server hit: the caster may have moved
        /// during Hit Delay, while SkillPos still points along the cast aim.
        /// </summary>
        private void PlayFromAnchor(SkillDefinition definition, bool facingLeft)
        {
            Transform anchor = ResolveAnchor(definition.Anchor);
            Vector3 position = anchor.TransformPoint(definition.LocalPosition);
            Quaternion rotation = anchor.rotation * GetVisualLocalRotation(definition, facingLeft, anchor == skillPosition);
            PlayDetached(definition, position, rotation);
        }

        private void UpdateDelayed()
        {
            for (int index = _delayed.Count - 1; index >= 0; index--)
            {
                DelayedVisual delayed = _delayed[index];
                if (Time.time < delayed.PlayAt)
                    continue;

                _delayed.RemoveAt(index);
                if (delayed.Ground)
                    PlayGroundTargetAt(delayed.Skill, delayed.Spot);
                else
                    PlayFromAnchor(delayed.Skill, delayed.FacingLeft);
            }
        }

        private void UpdateReleases()
        {
            for (int index = _releases.Count - 1; index >= 0; index--)
            {
                PendingRelease release = _releases[index];
                if (Time.time < release.PlayAt)
                    continue;

                _releases.RemoveAt(index);
                PlayProjectile(release.Skill, release.FacingLeft, release.Angle);
            }
        }

        /// <summary>
        /// Draws one shot a turret fired (origin and direction come from the server): flies straight for Turret Shot Range.
        /// </summary>
        public void PlayTurretShot(SkillDefinition skill, Vector2 origin, Vector2 direction)
        {
            if (skill == null || skill.TurretShotPrefab == null)
                return;

            Vector2 forward = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            float angle = Mathf.Atan2(forward.y, forward.x) * Mathf.Rad2Deg;
            float z = CanOrbit ? GroundTargetCenter.z : transform.position.z;

            PooledVisual visual = GetPrefabVisual(skill.TurretShotPrefab);
            visual.GameObject.transform.SetParent(null, true);
            visual.GameObject.transform.SetPositionAndRotation(
                new Vector3(origin.x, origin.y, z),
                Quaternion.Euler(0f, 0f, angle) * Quaternion.Euler(skill.TurretShotEulerAngles));
            visual.Play();
            _projectiles.Add(new FlyingVisual(
                visual,
                (Vector3)(forward * skill.TurretShotSpeed),
                Time.time + skill.TurretShotRange / skill.TurretShotSpeed));
        }

        private PooledVisual GetPrefabVisual(GameObject prefab)
        {
            if (!_prefabPool.TryGetValue(prefab, out List<PooledVisual> visuals))
            {
                visuals = new List<PooledVisual>();
                _prefabPool.Add(prefab, visuals);
            }

            foreach (PooledVisual visual in visuals)
            {
                if (!visual.GameObject.activeSelf)
                    return visual;
            }

            GameObject instance = Instantiate(prefab);
            instance.name = $"{prefab.name}_Pooled";
            DepthSort.SetEffectOrder(instance, DepthSort.EffectOrder);
            instance.SetActive(false);
            instance.transform.SetParent(effectContainer, false);
            var created = new PooledVisual(instance);
            visuals.Add(created);
            return created;
        }

        /// <summary>Ground targets are measured from SkillPos's parent, like the server hit (CharacterSkillCaster).</summary>
        private Vector3 GroundTargetCenter => skillPosition.parent.position;

        private void UpdateChains()
        {
            for (int index = _chains.Count - 1; index >= 0; index--)
            {
                PendingChain chain = _chains[index];
                SkillDefinition skill = chain.Skill;
                while (chain.Detonated < skill.ChainCount
                    && Time.time >= chain.StartTime + chain.Detonated * skill.ChainInterval)
                {
                    // By default only the position follows the aim: explosions keep the prefab's authored
                    // orientation (plus Local Euler Angles). Chain Rotates With Aim turns them with the aim too.
                    float distance = skill.ChainStartRadius + chain.Detonated * skill.ChainSpacing;
                    Quaternion rotation = Quaternion.Euler(skill.LocalEulerAngles);
                    if (skill.ChainRotatesWithAim)
                        rotation = chain.Turn * rotation;
                    Vector3 position = chain.Origin + chain.Turn * Vector3.right * distance + skill.LocalPosition;

                    PooledVisual visual = GetAvailableVisual(skill);
                    visual.GameObject.transform.SetParent(null, true);
                    visual.GameObject.transform.SetPositionAndRotation(position, rotation);
                    visual.Play();
                    _projectiles.Add(new FlyingVisual(visual, Vector3.zero, Time.time + visual.Lifetime));
                    chain.Detonated++;
                }

                if (chain.Detonated >= skill.ChainCount)
                    _chains.RemoveAt(index);
            }
        }

        /// <summary>
        /// Shows <paramref name="skill"/>'s aim indicator on the shared orbit circle (at the skill's
        /// own indicator radius), turned toward <paramref name="aim"/>. Zero aim keeps the current angle.
        /// A skill leaving several summons (wall pieces) shows one indicator per piece, lined up across the aim
        /// exactly where the server places them (Summon Spacing).
        /// </summary>
        public void ShowAimIndicator(SkillDefinition skill, Vector2 aim, int skillLevel = 1)
        {
            GameObject prefab = skill != null ? skill.AimIndicatorPrefab : null;
            if (prefab == null || !CanOrbit)
            {
                HideAimIndicator();
                return;
            }

            GameObject indicator = ShowIndicator(prefab, ref _shownAimIndicator);

            if (skill.HitShape == SkillHitShape.Self)
            {
                // Buff around the caster: the circle sits on the body and shows who Ally Radius reaches.
                HideIndicator(ref _shownRangeIndicator);
                indicator.transform.SetPositionAndRotation(GroundTargetCenter, Quaternion.identity);
                PlaceSummonRow(skill, skillLevel, indicator, GroundTargetCenter, Vector2.right, Quaternion.identity, Vector3.one * skill.AimIndicatorScale);
                return;
            }

            if (skill.IsGroundTargeted)
            {
                // Range circle around the player; the target circle moves inside it and reaches its edge at a full drag.
                Vector3 center = GroundTargetCenter;
                if (skill.RangeIndicatorPrefab != null)
                    ShowIndicator(skill.RangeIndicatorPrefab, ref _shownRangeIndicator).transform.SetPositionAndRotation(center, Quaternion.identity);
                else
                    HideIndicator(ref _shownRangeIndicator);

                Vector2 facing = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector2.right;
                indicator.transform.SetPositionAndRotation(center + (Vector3)skill.GetGroundTargetOffset(aim), Quaternion.identity);
                PlaceSummonRow(skill, skillLevel, indicator, center, facing, Quaternion.identity, Vector3.one * skill.AimIndicatorScale);
                return;
            }

            HideIndicator(ref _shownRangeIndicator);
            float angle = aim.sqrMagnitude > 0.0001f ? Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg : _orbitAngle;
            GetOrbitPose(angle, skill.AimIndicatorRadius, out Vector3 position, out Quaternion turn);
            Quaternion rotation = turn * Quaternion.Euler(skill.AimIndicatorEulerAngles);
            indicator.transform.SetPositionAndRotation(position, rotation);
            // Indicators are pooled per prefab, so every show sets the scale of the skill using it.
            indicator.transform.localScale = Vector3.one * skill.AimIndicatorScale;
            Vector3 orbitCenter = skillPosition.parent.TransformPoint(_orbitCenter);
            PlaceSummonRow(skill, skillLevel, indicator, orbitCenter, turn * Vector3.right, rotation, Vector3.one * skill.AimIndicatorScale);
        }

        /// <summary>
        /// Summon skills: <paramref name="first"/> sits on the row center; spreads it plus extra copies exactly where
        /// the server stands the pieces (SkillDefinition.GetSummonPiecePose). Hides the copies otherwise.
        /// </summary>
        private void PlaceSummonRow(SkillDefinition skill, int skillLevel, GameObject first, Vector3 pivot, Vector2 facing,
            Quaternion rotation, Vector3 scale)
        {
            int count = skill.SummonPrefab != null ? skill.GetSummonCount(Mathf.Max(1, skillLevel)) : 1;
            if (_rowIndicatorPrefab != skill.AimIndicatorPrefab)
                ClearRowIndicators();

            Vector3 center = first.transform.position;
            float facingAngle = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;
            for (int index = 0; index < count; index++)
            {
                skill.GetSummonPiecePose(pivot, center, facing, index, count, out Vector2 position, out float angle);
                GameObject piece = index == 0 ? first : RowIndicator(skill.AimIndicatorPrefab, index - 1);
                // Each piece turns with its own facing (a curved row fans out).
                piece.transform.SetPositionAndRotation(new Vector3(position.x, position.y, center.z),
                    Quaternion.Euler(0f, 0f, angle - facingAngle) * rotation);
                piece.transform.localScale = scale;
            }

            for (int index = Mathf.Max(0, count - 1); index < _rowIndicators.Count; index++)
                _rowIndicators[index].SetActive(false);
        }

        private GameObject RowIndicator(GameObject prefab, int index)
        {
            _rowIndicatorPrefab = prefab;
            while (_rowIndicators.Count <= index)
            {
                GameObject copy = Instantiate(prefab, effectContainer, false);
                copy.name = $"{prefab.name}_AimIndicator_{_rowIndicators.Count + 2}";
                ScaleParticlesWithIndicator(copy);
                _rowIndicators.Add(copy);
            }

            GameObject indicator = _rowIndicators[index];
            indicator.SetActive(true);
            return indicator;
        }

        private void ClearRowIndicators()
        {
            foreach (GameObject indicator in _rowIndicators)
            {
                if (indicator != null)
                    Destroy(indicator);
            }

            _rowIndicators.Clear();
            _rowIndicatorPrefab = null;
        }

        public void HideAimIndicator()
        {
            HideIndicator(ref _shownAimIndicator);
            HideIndicator(ref _shownRangeIndicator);
            foreach (GameObject indicator in _rowIndicators)
            {
                if (indicator != null)
                    indicator.SetActive(false);
            }
        }

        /// <summary>Activates the pooled instance of <paramref name="prefab"/> in the <paramref name="shown"/> slot.</summary>
        private GameObject ShowIndicator(GameObject prefab, ref GameObject shown)
        {
            if (!_aimIndicators.TryGetValue(prefab, out GameObject indicator) || indicator == null)
            {
                indicator = Instantiate(prefab, effectContainer, false);
                indicator.name = $"{prefab.name}_AimIndicator";
                ScaleParticlesWithIndicator(indicator);
                _aimIndicators[prefab] = indicator;
            }

            if (shown != indicator)
            {
                HideIndicator(ref shown);
                shown = indicator;
                indicator.SetActive(true);
            }

            return indicator;
        }

        /// <summary>
        /// Circle indicators are particles on child objects in Local scaling, which ignores the indicator's own scale;
        /// Hierarchy makes Aim Indicator Scale size them like sprite indicators.
        /// </summary>
        private static void ScaleParticlesWithIndicator(GameObject indicator)
        {
            foreach (ParticleSystem particles in indicator.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particles.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }
        }

        private static void HideIndicator(ref GameObject shown)
        {
            if (shown != null)
                shown.SetActive(false);
            shown = null;
        }

        private bool CanOrbit => _hasSkillPositionBasePosition && skillPosition != null && skillPosition.parent != null;

        /// <summary>World pose on the orbit circle: position at <paramref name="radius"/> and the turn for <paramref name="angle"/>.</summary>
        private void GetOrbitPose(float angle, float radius, out Vector3 position, out Quaternion turn)
        {
            Transform space = skillPosition.parent;
            Quaternion localTurn = Quaternion.Euler(0f, 0f, angle);
            Vector3 local = _orbitCenter + (Vector2)(localTurn * Vector3.right) * radius;
            local.z = _skillPositionBaseLocalPosition.z;
            position = space.TransformPoint(local);
            turn = space.rotation * localTurn;
        }

        /// <summary>Facing right = angle 0 on the orbit, facing left = angle 180.</summary>
        public void SetFacing(bool facingLeft)
        {
            if (!_hasSkillPositionBasePosition || skillPosition == null)
                return;

            ApplyOrbitAngle(facingLeft ? 180f : 0f);
        }

        /// <summary>
        /// Moves SkillPos around the orbit circle toward <paramref name="aim"/> and turns it by the
        /// same angle, so the effect rotates smoothly through every direction with no flip.
        /// </summary>
        public void SetAim(Vector2 aim)
        {
            if (!_hasSkillPositionBasePosition || skillPosition == null || aim.sqrMagnitude < 0.0001f)
                return;

            _aim = Vector2.ClampMagnitude(aim, 1f);
            ApplyOrbitAngle(Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg);
        }

        private void ApplyOrbitAngle(float angle)
        {
            _orbitAngle = angle;
            Quaternion turn = Quaternion.Euler(0f, 0f, angle);
            Vector3 localPosition = _orbitCenter + (Vector2)(turn * Vector3.right) * _orbitRadius;
            localPosition.z = _skillPositionBaseLocalPosition.z;

            skillPosition.localPosition = localPosition;
            skillPosition.localRotation = turn * _skillPositionBaseLocalRotation;
        }

        private void ResolveOrbit(Vector3 baseLocalPosition, out Vector2 center, out float radius)
        {
            if (useCustomOrbit)
            {
                center = orbitCenter;
                radius = orbitRadius;
                return;
            }

            center = new Vector2(0f, baseLocalPosition.y);
            radius = Mathf.Abs(baseLocalPosition.x);
        }

        private void OnDrawGizmosSelected()
        {
            Transform target = skillPosition;
            if (target == null)
            {
                var playerController = GetComponentInParent<PlayerController>();
                target = playerController != null ? playerController.SkillPosition : transform.Find("SkillPos");
            }

            if (target == null || target.parent == null)
                return;

            Vector3 basePosition = _hasSkillPositionBasePosition ? _skillPositionBaseLocalPosition : target.localPosition;
            ResolveOrbit(basePosition, out Vector2 center, out float radius);

            Transform space = target.parent;
            Gizmos.color = Color.yellow;
            Vector3 previous = space.TransformPoint(center + Vector2.right * radius);
            for (int step = 1; step <= 48; step++)
            {
                float angle = step * Mathf.PI * 2f / 48f;
                Vector3 next = space.TransformPoint(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }

            Gizmos.DrawWireSphere(space.TransformPoint(center), 0.02f);
        }

        private static Quaternion GetVisualLocalRotation(
            SkillDefinition definition,
            bool facingLeft,
            bool anchorAlreadyFaces)
        {
            var rotation = Quaternion.Euler(definition.LocalEulerAngles);
            if (definition.RotateWithFacing && facingLeft && !anchorAlreadyFaces)
                rotation *= Quaternion.Euler(0f, 0f, 180f);

            return rotation;
        }

        public void StopSkillVisual()
        {
            if (_activeVisual == null)
                return;

            _activeVisual.Stop();
            if (effectContainer != null && _activeVisual.GameObject != null)
                _activeVisual.GameObject.transform.SetParent(effectContainer, false);
            _activeVisual = null;
        }

        private void StopProjectile(int index)
        {
            PooledVisual visual = _projectiles[index].Visual;
            _projectiles.RemoveAt(index);
            visual.Stop();
            if (effectContainer != null && visual.GameObject != null)
                visual.GameObject.transform.SetParent(effectContainer, false);
        }

        private void StopAllSkillVisuals()
        {
            if (_activeVisual != null)
                StopSkillVisual();

            _chains.Clear();
            _delayed.Clear();
            _releases.Clear();
            for (int index = _projectiles.Count - 1; index >= 0; index--)
            {
                if (_projectiles[index].Visual.GameObject != null)
                    StopProjectile(index);
                else
                    _projectiles.RemoveAt(index);
            }

            HideAimIndicator();

            foreach (var visuals in _pool.Values)
            {
                foreach (var visual in visuals)
                {
                    if (visual.GameObject != null && visual.GameObject.activeSelf)
                        visual.Stop();
                }
            }
        }

        private Transform ResolveAnchor(SkillVisualAnchor anchor)
        {
            if (anchor == SkillVisualAnchor.SkillPosition && skillPosition != null)
                return skillPosition;

            return transform;
        }

        private PooledVisual GetAvailableVisual(SkillDefinition definition)
        {
            if (!_pool.TryGetValue(definition, out var visuals))
            {
                visuals = new List<PooledVisual>();
                _pool.Add(definition, visuals);
            }

            foreach (var visual in visuals)
            {
                if (!visual.GameObject.activeSelf)
                    return visual;
            }

            PooledVisual pooledVisual = CreateVisual(definition);
            visuals.Add(pooledVisual);
            return pooledVisual;
        }

        private void WarmPool()
        {
            if (skillDefinition == null || skillDefinition.VisualPrefab == null)
                return;

            if (!_pool.TryGetValue(skillDefinition, out List<PooledVisual> visuals))
            {
                visuals = new List<PooledVisual>();
                _pool.Add(skillDefinition, visuals);
            }

            while (visuals.Count < Mathf.Max(1, initialPoolSize))
            {
                PooledVisual visual = CreateVisual(skillDefinition);
                visual.Stop();
                visuals.Add(visual);
            }
        }

        private PooledVisual CreateVisual(SkillDefinition definition)
        {
            var instance = Instantiate(definition.VisualPrefab);
            instance.name = $"{definition.VisualPrefab.name}_Pooled";
            // Detached skill effects draw above every actor (see DepthSort).
            DepthSort.SetEffectOrder(instance, DepthSort.EffectOrder);
            instance.SetActive(false);
            instance.transform.SetParent(effectContainer, false);
            return new PooledVisual(instance);
        }

        /// <summary>A skill visual waiting for its Hit Delay to pass.</summary>
        private readonly struct DelayedVisual
        {
            public readonly SkillDefinition Skill;
            public readonly bool Ground;
            public readonly Vector3 Spot;
            public readonly Quaternion Rotation;
            public readonly float PlayAt;
            public readonly bool FacingLeft;

            public DelayedVisual(SkillDefinition skill, bool ground, Vector3 spot, Quaternion rotation, float playAt)
            {
                Skill = skill;
                Ground = ground;
                Spot = spot;
                Rotation = rotation;
                PlayAt = playAt;
                FacingLeft = false;
            }

            private DelayedVisual(SkillDefinition skill, bool facingLeft, float playAt)
            {
                Skill = skill;
                Ground = false;
                Spot = Vector3.zero;
                Rotation = Quaternion.identity;
                PlayAt = playAt;
                FacingLeft = facingLeft;
            }

            /// <summary>Non-ground visual whose pose is taken from its anchor when it plays.</summary>
            public static DelayedVisual FollowingCaster(SkillDefinition skill, bool facingLeft, float playAt)
            {
                return new DelayedVisual(skill, facingLeft, playAt);
            }
        }

        /// <summary>A projectile waiting for its Release Delay (the animation's release frame).</summary>
        private readonly struct PendingRelease
        {
            public readonly SkillDefinition Skill;
            public readonly bool FacingLeft;
            public readonly float Angle;
            public readonly float PlayAt;

            public PendingRelease(SkillDefinition skill, bool facingLeft, float angle, float playAt)
            {
                Skill = skill;
                FacingLeft = facingLeft;
                Angle = angle;
                PlayAt = playAt;
            }
        }

        private sealed class PendingChain
        {
            public readonly SkillDefinition Skill;
            public readonly Vector3 Origin;
            public readonly Quaternion Turn;
            public readonly float StartTime;
            public int Detonated;

            public PendingChain(SkillDefinition skill, Vector3 origin, Quaternion turn, float startTime)
            {
                Skill = skill;
                Origin = origin;
                Turn = turn;
                StartTime = startTime;
            }
        }

        /// <summary>A detached visual that moves at Velocity (zero = stays put) until EndTime.</summary>
        private readonly struct FlyingVisual
        {
            public readonly PooledVisual Visual;
            public readonly Vector3 Velocity;
            public readonly float EndTime;

            public FlyingVisual(PooledVisual visual, Vector3 velocity, float endTime)
            {
                Visual = visual;
                Velocity = velocity;
                EndTime = endTime;
            }
        }

        private sealed class PooledVisual
        {
            private readonly ParticleSystem[] _particleSystems;
            private readonly Vector3 _initialLocalScale;

            public GameObject GameObject { get; }

            /// <summary>Seconds until every non-looping particle has finished (1s if any system loops).</summary>
            public float Lifetime { get; }

            public PooledVisual(GameObject gameObject)
            {
                GameObject = gameObject;
                _particleSystems = gameObject.GetComponentsInChildren<ParticleSystem>(true);
                _initialLocalScale = gameObject.transform.localScale;
                Lifetime = ResolveLifetime(_particleSystems);
            }

            private static float ResolveLifetime(ParticleSystem[] particleSystems)
            {
                float lifetime = 0f;
                foreach (var particleSystem in particleSystems)
                {
                    ParticleSystem.MainModule main = particleSystem.main;
                    if (main.loop)
                        return 1f;

                    lifetime = Mathf.Max(lifetime, main.startDelay.constantMax + main.duration + main.startLifetime.constantMax);
                }

                return lifetime > 0f ? lifetime : 1f;
            }

            public void Play()
            {
                GameObject.transform.localScale = _initialLocalScale;
                GameObject.SetActive(true);

                foreach (var particleSystem in _particleSystems)
                {
                    particleSystem.Clear(true);
                    particleSystem.Play(true);
                }
            }

            public void Stop()
            {
                foreach (var particleSystem in _particleSystems)
                {
                    particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }

                GameObject.SetActive(false);
            }
        }
    }
}
