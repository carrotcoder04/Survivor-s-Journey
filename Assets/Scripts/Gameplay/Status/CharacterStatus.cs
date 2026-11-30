using System;
using Fusion;
using Gameplay.Combat;
using Gameplay.Data;
using Gameplay.Stats;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Status effects on one character (player or enemy), owned by the server and replicated to every peer.
    /// Skills apply effects through <see cref="ServerApply"/>; movement, combat, vitals and enemy AI read the
    /// small queries below. What each effect does lives in its <see cref="IStatusEffectHandler"/>.
    /// Without this component (or before it spawns) every query returns the "no effect" value.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterStatus : NetworkBehaviour
    {
        public const int Capacity = 8;
        private const string AttackModifierSource = "status-attack";

        public struct StatusEntry : INetworkStruct
        {
            public byte Type;
            public float Magnitude;
            public TickTimer Until;
            public NetworkId Source;
            /// <summary>Source skill power at apply time (DamageOverTime).</summary>
            public float Power;
        }

        [Networked, Capacity(Capacity)]
        private NetworkArray<StatusEntry> _entries => default;

        [Networked]
        public float ShieldRemaining { get; private set; }

        [Networked, OnChangedRender(nameof(OnEntriesChanged))]
        private int _version { get; set; }

        private CharacterVitals _vitals;
        private CharacterStats _stats;
        private EnemyController _enemy;
        private Rigidbody2D _body;
        private float _appliedAttackMultiplier = 1f;

        /// <summary>Raised on every peer when the set of effects changes (used by CharacterStatusView).</summary>
        public event Action Changed;

        public CharacterVitals Vitals => _vitals;
        public CharacterStats Stats => _stats;
        public Vector2 Position => transform.position;
        public bool IsReady => Object != null && Object.IsValid && Runner != null;

        public bool IsStunned => Has(StatusEffectType.Stun);
        public float MoveSpeedMultiplier => StatusEffectRules.SlowMultiplier(GetMagnitude(StatusEffectType.Slow));
        public float DamageReduction => GetMagnitude(StatusEffectType.DamageReduction);
        public float AttackMultiplier => 1f + GetMagnitude(StatusEffectType.AttackUp);

        /// <summary>The character that taunted this one, while the taunt lasts; otherwise null.</summary>
        public NetworkObject TauntSource
        {
            get
            {
                int index = FindActive(StatusEffectType.Taunt);
                if (index < 0)
                    return null;

                NetworkId id = _entries[index].Source;
                return id.IsValid && Runner.TryFindObject(id, out NetworkObject source) ? source : null;
            }
        }

        /// <summary>The CharacterStatus of the character <paramref name="component"/> belongs to, or null.</summary>
        public static CharacterStatus Find(Component component)
        {
            if (component == null)
                return null;

            NetworkObject owner = component.GetComponentInParent<NetworkObject>();
            return owner != null ? owner.GetComponentInChildren<CharacterStatus>(true) : null;
        }

        private void Awake()
        {
            CacheReferences();
        }

        public override void Spawned()
        {
            CacheReferences();
            OnEntriesChanged();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            _stats?.RemoveModifiersFromSource(AttackModifierSource);
            _appliedAttackMultiplier = 1f;
        }

        public bool Has(StatusEffectType type)
        {
            return FindActive(type) >= 0;
        }

        public float GetMagnitude(StatusEffectType type)
        {
            int index = FindActive(type);
            return index >= 0 ? _entries[index].Magnitude : 0f;
        }

        /// <summary>
        /// Server: applies <paramref name="spec"/> (boss immunity, then stacking, then the handler).
        /// <paramref name="source"/> is the caster (taunt target); <paramref name="hitCenter"/> is where the
        /// hit landed (knockback / pull direction); <paramref name="sourceSkillPower"/> scales DamageOverTime.
        /// </summary>
        /// <returns>True when the effect took hold.</returns>
        public bool ServerApply(StatusEffectSpec spec, NetworkObject source, Vector2 hitCenter, float sourceSkillPower)
        {
            if (!IsReady || !HasStateAuthority || spec.type == StatusEffectType.None)
                return false;

            if (_vitals != null && _vitals.IsDead)
                return false;

            if (!StatusEffectRules.AdjustForTier(spec.type, spec.magnitude, IsBossTier, out float magnitude))
                return false;

            IStatusEffectHandler handler = StatusEffectHandlers.Get(spec.type);
            if (handler == null)
                return false;

            var applied = new StatusEffectSpec(spec.type, magnitude, spec.duration);
            if (StatusEffectRules.IsInstant(spec.type))
            {
                var instant = new StatusEntry
                {
                    Type = (byte)spec.type,
                    Magnitude = magnitude,
                    Power = sourceSkillPower,
                    Source = source != null ? source.Id : default
                };
                handler.OnApply(this, ref instant, applied, hitCenter, sourceSkillPower);
                return true;
            }

            if (spec.duration <= 0f)
                return false;

            int index = FindSlot(spec.type, out bool existing);
            if (index < 0)
                return false;

            StatusEntry entry = _entries[index];
            if (existing)
            {
                float remaining = entry.Until.RemainingTime(Runner) ?? 0f;
                StatusEffectRules.Merge(entry.Magnitude, remaining, magnitude, spec.duration, out float merged, out float time);
                entry.Magnitude = merged;
                entry.Until = TickTimer.CreateFromSeconds(Runner, time);
                entry.Power = Mathf.Max(entry.Power, sourceSkillPower);
            }
            else
            {
                entry = new StatusEntry
                {
                    Type = (byte)spec.type,
                    Magnitude = magnitude,
                    Until = TickTimer.CreateFromSeconds(Runner, spec.duration),
                    Power = sourceSkillPower
                };
            }

            // The latest source wins (a new taunt pulls aggro to the newest taunter).
            if (source != null)
                entry.Source = source.Id;

            handler.OnApply(this, ref entry, applied, hitCenter, sourceSkillPower);
            _entries.Set(index, entry);
            _version++;
            return true;
        }

        /// <summary>Server: damage after DamageReduction and the shield; what is left goes to health.</summary>
        public float ServerAbsorbDamage(float amount)
        {
            if (!IsReady || !HasStateAuthority || amount <= 0f)
                return amount;

            float shield = Has(StatusEffectType.Shield) ? ShieldRemaining : 0f;
            float damage = StatusEffectRules.ApplyIncomingDamage(amount, DamageReduction, shield, out float shieldLeft);
            if (shield > 0f)
            {
                ShieldRemaining = shieldLeft;
                if (shieldLeft <= 0f)
                    Remove(StatusEffectType.Shield);
            }

            return damage;
        }

        /// <summary>Server: sets the remaining shield (ShieldEffect).</summary>
        public void ServerSetShield(float amount)
        {
            if (IsReady && HasStateAuthority)
                ShieldRemaining = Mathf.Max(0f, amount);
        }

        /// <summary>Server: moves the character (knockback / pull); NetworkTransform replicates it.</summary>
        public void ServerDisplace(Vector2 delta)
        {
            if (!IsReady || !HasStateAuthority || delta.sqrMagnitude <= 0f)
                return;

            Transform root = Object.transform;
            Vector3 position = root.position + (Vector3)delta;
            root.position = position;
            if (_body != null)
                _body.position = position;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority)
                return;

            bool dead = _vitals != null && _vitals.IsDead;
            for (int index = 0; index < Capacity; index++)
            {
                StatusEntry entry = _entries[index];
                if (entry.Type == 0)
                    continue;

                if (dead || entry.Until.ExpiredOrNotRunning(Runner))
                {
                    ClearSlot(index, entry);
                    continue;
                }

                IStatusEffectHandler handler = StatusEffectHandlers.Get((StatusEffectType)entry.Type);
                if (handler == null)
                    continue;

                handler.OnTick(this, ref entry, Runner.DeltaTime);
                _entries.Set(index, entry);
            }

            SyncAttackModifier();
        }

        private bool IsBossTier
        {
            get
            {
                EnemyDefinition definition = _enemy != null ? _enemy.Definition : null;
                return definition != null && definition.IsBossLike;
            }
        }

        private int FindActive(StatusEffectType type)
        {
            if (!IsReady)
                return -1;

            for (int index = 0; index < Capacity; index++)
            {
                StatusEntry entry = _entries[index];
                if (entry.Type == (byte)type && entry.Until.IsRunning && !entry.Until.Expired(Runner))
                    return index;
            }

            return -1;
        }

        /// <summary>The slot already holding <paramref name="type"/>, else the first free one (-1 when full).</summary>
        private int FindSlot(StatusEffectType type, out bool existing)
        {
            existing = false;
            int free = -1;
            for (int index = 0; index < Capacity; index++)
            {
                StatusEntry entry = _entries[index];
                if (entry.Type == (byte)type)
                {
                    existing = !entry.Until.ExpiredOrNotRunning(Runner);
                    return index;
                }

                if (free < 0 && (entry.Type == 0 || entry.Until.ExpiredOrNotRunning(Runner)))
                    free = index;
            }

            return free;
        }

        private void Remove(StatusEffectType type)
        {
            for (int index = 0; index < Capacity; index++)
            {
                StatusEntry entry = _entries[index];
                if (entry.Type == (byte)type)
                    ClearSlot(index, entry);
            }
        }

        private void ClearSlot(int index, StatusEntry entry)
        {
            if (entry.Type == (byte)StatusEffectType.Shield)
                ShieldRemaining = 0f;

            _entries.Set(index, default);
            _version++;
        }

        /// <summary>AttackUp only matters where damage is computed (the server), so it is applied there.</summary>
        private void SyncAttackModifier()
        {
            if (_stats == null)
                return;

            float multiplier = AttackMultiplier;
            if (Mathf.Approximately(multiplier, _appliedAttackMultiplier))
                return;

            _stats.RemoveModifiersFromSource(AttackModifierSource);
            if (!Mathf.Approximately(multiplier, 1f))
                _stats.AddModifier(CharacterStatId.Attack, multiplier, StatModifierOperation.Multiplicative, AttackModifierSource);
            _appliedAttackMultiplier = multiplier;
        }

        private void OnEntriesChanged()
        {
            Changed?.Invoke();
        }

        private void CacheReferences()
        {
            NetworkObject owner = GetComponentInParent<NetworkObject>();
            Component scope = owner != null ? owner : (Component)this;
            if (_vitals == null)
                _vitals = scope.GetComponentInChildren<CharacterVitals>(true);
            if (_stats == null)
                _stats = _vitals != null && _vitals.Stats != null ? _vitals.Stats : scope.GetComponentInChildren<CharacterStats>(true);
            if (_enemy == null)
                _enemy = scope.GetComponentInChildren<EnemyController>(true);
            if (_body == null)
                _body = scope.GetComponent<Rigidbody2D>();
        }
    }
}
