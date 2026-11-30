using System.Collections.Generic;
using Fusion;
using Gameplay;
using Gameplay.Combat;
using Gameplay.Data;
using Gameplay.Environment;
using Gameplay.Stats;
using UnityEngine;

namespace Network.Photon
{
    public enum EnemyState : byte
    {
        Idle = 0,
        Chase = 1,
        Windup = 2,
        Strike = 3,
        Dead = 4
    }

    /// <summary>
    /// Server-authoritative enemy added to an existing art prefab (Assets/Clone/.../avatar).
    /// The dedicated server runs AI, movement, attacks and death; clients only render the replicated
    /// state through the prefab's own Animator (state names are checked with Animator.HasState).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyController : NetworkBehaviour
    {
        private const string WaveModifierSource = "wave-scaling";
        private const float StrikePresentationSeconds = 0.3f;
        private const float DeathDespawnSeconds = 1.5f;

        private static readonly List<EnemyController> ActiveEnemies = new List<EnemyController>();
        // Scratch buffers for target selection (server tick only, never held across calls).
        private static readonly List<CharacterVitals> CandidateVitals = new List<CharacterVitals>();
        private static readonly List<Vector2> CandidatePositions = new List<Vector2>();

        // Animator state names used by the Clone enemy controllers, in fallback order.
        private static readonly string[] IdleStates = { "Idle" };
        private static readonly string[] ChaseStates = { "Run", "FastRun", "Idle" };
        private static readonly string[] WindupStates = { "Normal_Attack1_Ready", "Skill_Attack1_Ready", "Idle" };
        private static readonly string[] StrikeStates = { "Normal_Attack1", "Skill_Attack1", "Idle" };
        private static readonly string[] DeathStates = { "Death" };

        [SerializeField] private CharacterVitals vitals;
        [SerializeField] private CharacterStats stats;
        [SerializeField] private Animator animator;
        [SerializeField] private SpriteRenderer spriteRenderer;

        [Networked] public int DefinitionIndex { get; private set; }
        [Networked] public int SpawnSerial { get; private set; }
        [Networked] public int WaveNumber { get; private set; }
        [Networked] private byte _state { get; set; }
        [Networked] private NetworkBool _facingLeft { get; set; }
        [Networked] private int _attackSequence { get; set; }
        [Networked] private float _damageMultiplier { get; set; }
        [Networked] private TickTimer _attackCooldown { get; set; }
        [Networked] private TickTimer _stateTimer { get; set; }
        [Networked] private NetworkBool _deathReported { get; set; }

        private EnemyState _renderedState = (EnemyState)255;
        private int _renderedAttackSequence = -1;
        private bool _isServerProcess;
        private CharacterStatus _status;

        public static IReadOnlyList<EnemyController> All => ActiveEnemies;
        public EnemyState State => (EnemyState)_state;
        public CharacterVitals Vitals => vitals;
        public bool IsAlive => vitals != null && !vitals.IsDead && State != EnemyState.Dead;
        public EnemyDefinition Definition => MatchDirector.Config != null ? MatchDirector.Config.GetEnemy(DefinitionIndex) : null;

        private void Awake()
        {
            CacheReferences();
        }

        /// <summary>
        /// Called by MatchDirector from the spawn's OnBeforeSpawned callback (server only), so the enemy
        /// is fully configured before any peer sees it.
        /// </summary>
        public void ServerInitialize(int definitionIndex, int waveNumber, int spawnSerial, float healthMultiplier, float damageMultiplier)
        {
            CacheReferences();
            DefinitionIndex = definitionIndex;
            WaveNumber = waveNumber;
            SpawnSerial = spawnSerial;
            _damageMultiplier = Mathf.Max(0.1f, damageMultiplier);
            _state = (byte)EnemyState.Idle;

            if (stats != null)
            {
                stats.RemoveModifiersFromSource(WaveModifierSource);
                if (!Mathf.Approximately(healthMultiplier, 1f))
                    stats.AddModifier(CharacterStatId.MaxHealth, healthMultiplier, StatModifierOperation.Multiplicative, WaveModifierSource);
            }

            vitals?.ResetResources();
        }

        public override void Spawned()
        {
            CacheReferences();
            _isServerProcess = DedicatedServerLaunchOptions.IsDedicatedServerProcess;
            if (!ActiveEnemies.Contains(this))
                ActiveEnemies.Add(this);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            ActiveEnemies.Remove(this);
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority)
                return;

            if (State == EnemyState.Dead)
            {
                if (_stateTimer.Expired(Runner))
                    Runner.Despawn(Object);
                return;
            }

            if (vitals == null || vitals.IsDead)
            {
                EnterDeath();
                return;
            }

            if (!MatchDirector.IsGameplayRunning)
            {
                SetState(EnemyState.Idle);
                return;
            }

            _status ??= CharacterStatus.Find(this);
            if (_status != null && _status.IsStunned)
            {
                // A stun cancels the windup; the enemy picks up its AI again once the stun ends.
                SetState(EnemyState.Idle);
                _stateTimer = TickTimer.None;
                return;
            }

            EnemyDefinition definition = Definition;
            if (definition == null)
                return;

            CharacterVitals target = FindTarget(definition, out Vector2 toTarget, out float targetRadius);
            switch (State)
            {
                case EnemyState.Windup:
                    if (_stateTimer.ExpiredOrNotRunning(Runner))
                        ResolveStrike(definition, target, toTarget, targetRadius);
                    return;
                case EnemyState.Strike:
                    if (_stateTimer.ExpiredOrNotRunning(Runner))
                        SetState(target != null ? EnemyState.Chase : EnemyState.Idle);
                    return;
            }

            if (target == null)
            {
                SetState(EnemyState.Idle);
                return;
            }

            _facingLeft = toTarget.x < 0f;
            float reach = definition.AttackRange + definition.BodyRadius + targetRadius;
            if (toTarget.sqrMagnitude <= reach * reach)
            {
                if (_attackCooldown.ExpiredOrNotRunning(Runner))
                {
                    SetState(EnemyState.Windup);
                    _stateTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0.05f, definition.AttackWindup));
                    _attackSequence++;
                }
                else
                {
                    SetState(EnemyState.Idle);
                }

                return;
            }

            SetState(EnemyState.Chase);
            MoveTowards(definition, toTarget);
        }

        public override void Render()
        {
            if (_isServerProcess)
                return;

            if (spriteRenderer != null)
                spriteRenderer.flipX = _facingLeft;

            EnemyState state = State;
            bool restartAttack = (state == EnemyState.Windup || state == EnemyState.Strike)
                && _renderedAttackSequence != _attackSequence;
            if (state == _renderedState && !restartAttack)
                return;

            _renderedState = state;
            if (state == EnemyState.Windup)
            {
                _renderedAttackSequence = _attackSequence;
                PresentWindup();
            }
            else if (state == EnemyState.Dead)
            {
                PresentDeath();
            }

            PlayFirstAvailable(GetStateNames(state));
        }

        // Clone effect under a Resources folder: prefabs/effects/Common/Explosion.prefab.
        private const string DeathEffectPath = "prefabs/effects/Common/Explosion";
        private static GameObject _deathEffect;
        private static readonly Color TelegraphColor = new Color(1f, 0.15f, 0.1f);

        /// <summary>Elites and bosses mark their strike area on the ground for the whole windup.</summary>
        private void PresentWindup()
        {
            EnemyDefinition definition = Definition;
            if (definition == null || definition.Tier == EnemyTier.Normal)
                return;

            // The same reach the server re-checks when the strike lands (ResolveStrike), plus a body's width.
            float reach = (definition.AttackRange + definition.BodyRadius) * 1.25f + 0.1f;
            AttackTelegraph.Show(transform, reach, definition.AttackWindup, TelegraphColor);
        }

        /// <summary>A burst where the enemy dies; elites and bosses are bigger and shake the screen.</summary>
        private void PresentDeath()
        {
            EnemyDefinition definition = Definition;
            EnemyTier tier = definition != null ? definition.Tier : EnemyTier.Normal;
            if (_deathEffect == null)
                _deathEffect = Resources.Load<GameObject>(DeathEffectPath);

            if (_deathEffect != null)
            {
                Vector3 center = spriteRenderer != null ? spriteRenderer.bounds.center : transform.position;
                GameObject burst = Instantiate(_deathEffect, center, Quaternion.identity);
                DepthSort.SetEffectOrder(burst, DepthSort.HitEffectOrder);
                burst.transform.localScale *= tier == EnemyTier.Normal ? 0.5f : tier == EnemyTier.Elite ? 0.8f : 1.3f;
                Destroy(burst, 2f);
            }

            if (tier == EnemyTier.Elite)
                CameraShake.Shake(0.04f, 0.2f);
            else if (tier != EnemyTier.Normal)
                CameraShake.Shake(0.12f, 0.45f);
        }

        private void ResolveStrike(EnemyDefinition definition, CharacterVitals target, Vector2 toTarget, float targetRadius)
        {
            SetState(EnemyState.Strike);
            _stateTimer = TickTimer.CreateFromSeconds(Runner, StrikePresentationSeconds);
            _attackCooldown = TickTimer.CreateFromSeconds(Runner, definition.AttackInterval);

            // The server re-checks range at the moment of impact: dodging during the windup works.
            float reach = (definition.AttackRange + definition.BodyRadius) * 1.25f + targetRadius;
            if (target == null || target.IsDead || toTarget.sqrMagnitude > reach * reach)
                return;

            // A stone wall between them takes the blow.
            Vector2 position = transform.position;
            if (StoneBarrier.BlocksLine(position, position + toTarget))
                return;

            if (Random.value < CharacterStatRules.GetDodgeRate(target.Stats))
                return;

            DamageResult damage = CombatDamageCalculator.CalculateBasicAttack(stats, target.Stats, Random.value);
            target.ApplyDamage(damage.Amount * _damageMultiplier, damage.IsCritical);
        }

        private void MoveTowards(EnemyDefinition definition, Vector2 toTarget)
        {
            Vector2 position = transform.position;
            Vector2 direction = toTarget.normalized;

            // Light separation so a wave does not collapse into a single stack.
            Vector2 separation = Vector2.zero;
            float spacing = definition.BodyRadius * 2f;
            foreach (EnemyController other in ActiveEnemies)
            {
                if (other == this || other == null || !other.IsAlive)
                    continue;

                Vector2 away = position - (Vector2)other.transform.position;
                float distance = away.magnitude;
                if (distance > 0.0001f && distance < spacing)
                    separation += away / distance * (1f - distance / spacing);
            }

            float speed = CharacterStatRules.GetMoveSpeed(stats) * (_status != null ? _status.MoveSpeedMultiplier : 1f);
            Vector2 velocity = (direction + separation * 0.8f).normalized * speed;
            // Stone walls stop the body; it slides along them.
            Vector2 next = StoneBarrier.TryResolveMove(position, position + velocity * Runner.DeltaTime, definition.BodyRadius);
            transform.position = new Vector3(next.x, next.y, transform.position.z);
        }

        /// <summary>
        /// Defend-core mode: the core, or a living player inside the aggro radius. Without a core the
        /// enemy chases the closest living player anywhere (original co-op behaviour).
        /// </summary>
        private CharacterVitals FindTarget(EnemyDefinition definition, out Vector2 toTarget, out float targetRadius)
        {
            toTarget = Vector2.zero;
            targetRadius = 0f;
            Vector2 position = transform.position;

            // A taunt overrides normal targeting while the taunter is alive and hostile.
            NetworkObject taunter = _status != null ? _status.TauntSource : null;
            CharacterVitals taunterVitals = taunter != null ? taunter.GetComponentInChildren<CharacterVitals>(true) : null;
            if (taunterVitals != null && !taunterVitals.IsDead && SkillTargetResolver.IsHostile(vitals, taunterVitals))
            {
                toTarget = (Vector2)taunterVitals.transform.position - position;
                return taunterVitals;
            }

            CandidateVitals.Clear();
            CandidatePositions.Clear();
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                CharacterVitals playerVitals = player != null && player.Controller != null ? player.Controller.Vitals : null;
                if (playerVitals == null || playerVitals.IsDead || !SkillTargetResolver.IsHostile(vitals, playerVitals))
                    continue;

                // Freshly respawned players next to a besieged core are ignored for a moment.
                if (player.SpawnProtection.IsRunning && !player.SpawnProtection.Expired(Runner))
                    continue;

                // A character whose owner lost the connection stands still until they rejoin: leave it alone.
                if (player.IsDisconnected)
                    continue;

                CandidateVitals.Add(playerVitals);
                CandidatePositions.Add(playerVitals.transform.position);
            }

            DefenseCore core = DefenseCore.Current;
            int choice = core != null
                ? EnemyTargetRules.ChooseTarget(position, core.Position, core.IsAlive, CandidatePositions, definition.AggroRadius)
                : EnemyTargetRules.ChooseTarget(position, position, false, CandidatePositions, float.PositiveInfinity);

            if (choice == EnemyTargetRules.CoreTarget)
            {
                toTarget = core.Position - position;
                targetRadius = core.Radius;
                return core.Vitals;
            }

            if (choice < 0)
                return null;

            toTarget = CandidatePositions[choice] - position;
            return CandidateVitals[choice];
        }

        private void EnterDeath()
        {
            SetState(EnemyState.Dead);
            _stateTimer = TickTimer.CreateFromSeconds(Runner, DeathDespawnSeconds);
            if (_deathReported)
                return;

            _deathReported = true;
            MatchDirector.Active?.ServerOnEnemyKilled(this);
        }

        private void SetState(EnemyState state)
        {
            _state = (byte)state;
        }

        private void PlayFirstAvailable(string[] stateNames)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
                return;

            foreach (string stateName in stateNames)
            {
                int hash = Animator.StringToHash(stateName);
                if (!animator.HasState(0, hash))
                    continue;

                animator.CrossFadeInFixedTime(hash, 0.05f, 0, 0f);
                return;
            }
        }

        private static string[] GetStateNames(EnemyState state)
        {
            switch (state)
            {
                case EnemyState.Chase:
                    return ChaseStates;
                case EnemyState.Windup:
                    return WindupStates;
                case EnemyState.Strike:
                    return StrikeStates;
                case EnemyState.Dead:
                    return DeathStates;
                default:
                    return IdleStates;
            }
        }

        private void CacheReferences()
        {
            if (vitals == null)
                vitals = GetComponentInChildren<CharacterVitals>(true);
            if (stats == null)
                stats = GetComponentInChildren<CharacterStats>(true);
            if (animator == null)
                animator = GetComponentInChildren<Animator>(true);
            if (spriteRenderer == null)
                spriteRenderer = animator != null
                    ? animator.GetComponent<SpriteRenderer>()
                    : GetComponentInChildren<SpriteRenderer>(true);
        }
    }
}
