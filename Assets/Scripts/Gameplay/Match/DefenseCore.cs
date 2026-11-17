using System.Collections.Generic;
using Fusion;
using Gameplay;
using Gameplay.Combat;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// The core the team defends (scene NetworkObject at the map centre). Enemies walk to it and the
    /// match is lost when its CharacterVitals die. It sits on the Players team so player skills skip it.
    /// The server also makes it fight back: it shoots the closest enemy in range, releases a shock pulse
    /// (knockback + stun) when it is hit while below Pulse Health Ratio, and regenerates out of combat.
    /// Every peer draws the shots and pulses from replicated counters. All numbers are TEMPORARY balancing values.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterVitals))]
    public sealed class DefenseCore : NetworkBehaviour
    {
        [SerializeField] private CharacterVitals vitals;
        [Tooltip("Enemies stop this far from the centre to attack.")]
        [SerializeField, Min(0f)] private float radius = 0.35f;

        [Header("Attack")]
        [SerializeField, Min(0.1f)] private float attackRange = 2.2f;
        [SerializeField, Min(0.1f)] private float attackInterval = 1f;
        [Tooltip("Base damage of a shot (x the core's Skill Damage, minus the target's defense).")]
        [SerializeField, Min(0f)] private float attackDamage = 18f;
        [Tooltip("Visual flying from Muzzle to the target; the server already applied the damage.")]
        [SerializeField] private GameObject shotPrefab;
        [SerializeField, Min(0.1f)] private float shotSpeed = 6f;
        [SerializeField] private Transform muzzle;

        [Header("Defense pulse")]
        [Tooltip("A hit taken below this health ratio releases the pulse (when it is off cooldown).")]
        [SerializeField, Range(0f, 1f)] private float pulseHealthRatio = 0.7f;
        [SerializeField, Min(0.1f)] private float pulseRadius = 1.2f;
        [SerializeField, Min(0f)] private float pulseCooldown = 12f;
        [SerializeField, Min(0f)] private float pulseKnockback = 0.5f;
        [SerializeField, Min(0f)] private float pulseStunSeconds = 1f;
        [SerializeField] private GameObject pulseEffect;

        [Header("Regeneration")]
        [Tooltip("Seconds without being hit before the core starts healing.")]
        [SerializeField, Min(0f)] private float regenDelay = 4f;
        [Tooltip("Share of max health healed per second while out of combat.")]
        [SerializeField, Range(0f, 0.2f)] private float regenPerSecond = 0.02f;

        [Header("Presentation")]
        [SerializeField] private Animator animator;
        [SerializeField] private string attackState = "Normal_Attack1";

        [Networked] private TickTimer _attackTimer { get; set; }
        [Networked] private TickTimer _pulseTimer { get; set; }
        [Networked] private TickTimer _regenTimer { get; set; }
        [Networked] private int _shotCount { get; set; }
        [Networked] private Vector2 _shotTarget { get; set; }
        [Networked] private int _pulseCount { get; set; }

        private readonly List<FlyingShot> _shots = new List<FlyingShot>();
        private int _renderedShots;
        private int _renderedPulses;
        private bool _isServerProcess;

        public static DefenseCore Current { get; private set; }

        public CharacterVitals Vitals => vitals;
        public Vector2 Position => transform.position;
        public float Radius => radius;
        public bool IsAlive => vitals != null && !vitals.IsDead;

        private void Awake()
        {
            if (vitals == null)
                vitals = GetComponent<CharacterVitals>();
        }

        public override void Spawned()
        {
            Current = this;
            _isServerProcess = DedicatedServerLaunchOptions.IsDedicatedServerProcess;
            _renderedShots = _shotCount;
            _renderedPulses = _pulseCount;
            if (HasStateAuthority && vitals != null)
                vitals.DamageTaken += OnDamageTaken;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Current == this)
                Current = null;
            if (vitals != null)
                vitals.DamageTaken -= OnDamageTaken;
            foreach (FlyingShot shot in _shots)
            {
                if (shot.Visual != null)
                    Destroy(shot.Visual);
            }

            _shots.Clear();
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !IsAlive)
                return;

            if (_regenTimer.ExpiredOrNotRunning(Runner) && regenPerSecond > 0f && vitals.CurrentHealth < vitals.MaxHealth)
                vitals.Heal(vitals.MaxHealth * regenPerSecond * Runner.DeltaTime);

            if (_attackTimer.ExpiredOrNotRunning(Runner) && TryShoot())
                _attackTimer = TickTimer.CreateFromSeconds(Runner, attackInterval);
        }

        /// <summary>Server: the closest living enemy in range takes the shot; nobody in range keeps the core ready.</summary>
        private bool TryShoot()
        {
            EnemyController target = null;
            float best = attackRange * attackRange;
            foreach (EnemyController enemy in EnemyController.All)
            {
                if (enemy == null || !enemy.IsAlive || enemy.Vitals == null)
                    continue;

                float sqrDistance = ((Vector2)enemy.transform.position - Position).sqrMagnitude;
                if (sqrDistance <= best)
                {
                    best = sqrDistance;
                    target = enemy;
                }
            }

            if (target == null)
                return false;

            DamageResult damage = CombatDamageCalculator.CalculateSkill(vitals.Stats, target.Vitals.Stats, attackDamage, Random.value);
            target.Vitals.ApplyDamage(damage.Amount, damage.IsCritical);
            _shotTarget = target.transform.position;
            _shotCount++;
            return true;
        }

        /// <summary>Server: every hit pauses the regeneration; a hit while weakened releases the pulse.</summary>
        private void OnDamageTaken(CharacterVitals hit, float amount)
        {
            if (Runner == null)
                return;

            _regenTimer = TickTimer.CreateFromSeconds(Runner, regenDelay);
            if (vitals.HealthRatio > pulseHealthRatio || !_pulseTimer.ExpiredOrNotRunning(Runner))
                return;

            _pulseTimer = TickTimer.CreateFromSeconds(Runner, pulseCooldown);
            _pulseCount++;
            var knockback = new StatusEffectSpec(StatusEffectType.Knockback, pulseKnockback, 0f);
            var stun = new StatusEffectSpec(StatusEffectType.Stun, 1f, pulseStunSeconds);
            foreach (EnemyController enemy in EnemyController.All)
            {
                if (enemy == null || !enemy.IsAlive
                    || ((Vector2)enemy.transform.position - Position).sqrMagnitude > pulseRadius * pulseRadius)
                    continue;

                CharacterStatus status = CharacterStatus.Find(enemy.Vitals);
                if (status == null)
                    continue;

                status.ServerApply(knockback, Object, Position, 0f);
                status.ServerApply(stun, Object, Position, 0f);
            }
        }

        public override void Render()
        {
            if (_isServerProcess)
                return;

            if (_shotCount != _renderedShots)
            {
                _renderedShots = _shotCount;
                PlayShot(_shotTarget);
            }

            if (_pulseCount != _renderedPulses)
            {
                _renderedPulses = _pulseCount;
                if (pulseEffect != null)
                {
                    GameObject pulse = Instantiate(pulseEffect, transform.position, Quaternion.identity);
                    DepthSort.SetEffectOrder(pulse, DepthSort.GroundOrder);
                    Destroy(pulse, 3f);
                }
            }

            MoveShots();
        }

        private void PlayShot(Vector2 target)
        {
            if (animator != null && !string.IsNullOrEmpty(attackState))
                animator.Play(attackState, 0, 0f);
            if (shotPrefab == null)
                return;

            Vector3 start = muzzle != null ? muzzle.position : transform.position;
            Vector2 offset = target - (Vector2)start;
            float angle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
            GameObject visual = Instantiate(shotPrefab, start, Quaternion.Euler(0f, 0f, angle));
            DepthSort.SetEffectOrder(visual, DepthSort.EffectOrder);
            _shots.Add(new FlyingShot
            {
                Visual = visual,
                Start = start,
                End = new Vector3(target.x, target.y, start.z),
                StartTime = Time.time,
                Duration = Mathf.Max(0.05f, offset.magnitude / shotSpeed)
            });
        }

        private void MoveShots()
        {
            for (int index = _shots.Count - 1; index >= 0; index--)
            {
                FlyingShot shot = _shots[index];
                float t = (Time.time - shot.StartTime) / shot.Duration;
                if (shot.Visual == null || t >= 1f)
                {
                    if (shot.Visual != null)
                        Destroy(shot.Visual);
                    _shots.RemoveAt(index);
                    continue;
                }

                shot.Visual.transform.position = Vector3.Lerp(shot.Start, shot.End, t);
            }
        }

        private sealed class FlyingShot
        {
            public GameObject Visual;
            public Vector3 Start;
            public Vector3 End;
            public float StartTime;
            public float Duration;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, attackRange);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, pulseRadius);
        }
    }
}
