using System;
using Fusion;
using Gameplay.Resources;
using Gameplay.Stats;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    public enum CombatTeam
    {
        Players = 0,
        Enemies = 1
    }

    /// <summary>
    /// Owns authoritative HP/MP mutations and publishes one versioned network snapshot.
    /// Maximum values are published too, so clients never derive them from local stat state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterVitals : NetworkBehaviour
    {
        [SerializeField] private CharacterStats stats;
        [SerializeField] private CombatTeam team = CombatTeam.Players;
        [Tooltip("Restore mana every tick from the ManaRegen stat (state authority only).")]
        [SerializeField] private bool regenerateMana = true;
        [Tooltip("Restore health every tick from the HealthRegen stat (state authority only).")]
        [SerializeField] private bool regenerateHealth = true;

        [Networked]
        private float _networkCurrentHealth { get; set; }

        [Networked]
        private float _networkCurrentMana { get; set; }

        [Networked]
        private float _networkMaxHealth { get; set; }

        [Networked]
        private float _networkMaxMana { get; set; }

        [Networked]
        private NetworkBool _networkIsDead { get; set; }

        [Networked, OnChangedRender(nameof(OnNetworkStateChanged))]
        private int _networkStateVersion { get; set; }

        /// <summary>Counts hits that took health; every peer plays the hit feedback once per new hit.</summary>
        [Networked]
        private int _hitSequence { get; set; }

        /// <summary>All health ever lost to hits; peers show the difference since their last frame as a damage number.</summary>
        [Networked]
        private float _hitDamageTotal { get; set; }

        /// <summary>Counts critical hits; a frame whose hits include a new one plays the critical feedback.</summary>
        [Networked]
        private int _criticalSequence { get; set; }

        /// <summary>All health ever restored by visible heals (life steal, potions); peers show the difference as a green number.</summary>
        [Networked]
        private float _shownHealTotal { get; set; }

        private CharacterResourcePool _health;
        private CharacterResourcePool _mana;
        private CharacterStatus _status;
        private bool _hasNetworkState;
        private bool _subscribedToStats;
        private bool _renderedDeadState;
        private int _renderedHitSequence;
        private float _renderedHitDamage;
        private float _renderedHealTotal;
        private int _renderedCriticalSequence;

        public CharacterStats Stats => stats;
        public CombatTeam Team => team;
        public ICharacterResourceReader Health => _health;
        public ICharacterResourceReader Mana => _mana;
        public float MaxHealth => _health != null ? _health.Maximum : CharacterStatRules.GetMaxHealth(stats);
        public float MaxMana => _mana != null ? _mana.Maximum : CharacterStatRules.GetMaxMana(stats);
        public float CurrentHealth => _health != null ? _health.Current : 0f;
        public float CurrentMana => _mana != null ? _mana.Current : 0f;
        public float HealthRatio => _health != null ? _health.Ratio : 0f;
        public float ManaRatio => _mana != null ? _mana.Ratio : 0f;
        public bool IsDead => _hasNetworkState ? _networkIsDead : _health == null || _health.IsEmpty;

        public event Action<float, float> HealthChanged;
        public event Action<float, float> ManaChanged;
        public event Action<bool> DeathChanged;

        /// <summary>Raised on the state authority after damage was applied (amount, isCritical not tracked here).</summary>
        public event Action<CharacterVitals, float> DamageTaken;

        /// <summary>
        /// Raised on every peer (in Render) when the character was hit: health lost since the last frame and whether a
        /// critical hit was among those hits. Drives <see cref="HitFeedback"/>.
        /// </summary>
        public event Action<float, bool> Hit;

        /// <summary>Every peer: health restored by a visible heal (life steal, potion) since the last frame.</summary>
        public event Action<float> Healed;

        private void Awake()
        {
            CacheReferences();
            CreateResourcePools();
            SubscribeToChanges();
            UpdateMaximumsFromStats();
        }

        private void OnDestroy()
        {
            if (_health != null)
                _health.Changed -= OnHealthChanged;
            if (_mana != null)
                _mana.Changed -= OnManaChanged;
            if (_subscribedToStats && stats != null)
                stats.StatChanged -= OnStatChanged;
        }

        public override void Spawned()
        {
            CacheReferences();
            CreateResourcePools();
            SubscribeToChanges();
            _hasNetworkState = true;
            // Hits from before this peer saw the character are not replayed.
            _renderedHitSequence = _hitSequence;
            _renderedHitDamage = _hitDamageTotal;
            _renderedCriticalSequence = _criticalSequence;
            _renderedHealTotal = _shownHealTotal;
            if (GetComponent<HitFeedback>() == null)
                gameObject.AddComponent<HitFeedback>();
            // Players, enemies and the core draw by their depth on the map.
            DepthSort.Attach(Object.gameObject);

            if (HasStateAuthority)
            {
                UpdateMaximumsFromStats();
                _networkIsDead = _health.IsEmpty;
                PublishNetworkState();
            }
            else
            {
                ApplyReplicatedValues();
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || IsDead)
                return;

            if (regenerateMana && _mana != null && _mana.Current < _mana.Maximum)
            {
                float regen = CharacterStatRules.GetManaRegen(stats) * Runner.DeltaTime;
                if (regen > 0f)
                    RestoreMana(regen);
            }

            if (regenerateHealth && _health != null && _health.Current < _health.Maximum)
            {
                float regen = CharacterStatRules.GetHealthRegen(stats) * Runner.DeltaTime;
                if (regen > 0f)
                    Heal(regen);
            }
        }

        /// <param name="critical">Only for presentation: peers show a bigger number and a short hit freeze.</param>
        public float ApplyDamage(float amount, bool critical = false)
        {
            if (!CanModifyResources() || amount <= 0f || IsDead)
                return 0f;

            // Damage reduction and shields (status effects) take their share first.
            _status ??= CharacterStatus.Find(this);
            if (_status != null)
                amount = _status.ServerAbsorbDamage(amount);
            if (amount <= 0f)
                return 0f;

            float damage = _health.Decrease(amount);
            if (_health.IsEmpty)
                SetDeadState(true);

            if (damage > 0f && _hasNetworkState)
            {
                _hitSequence++;
                _hitDamageTotal += damage;
                if (critical)
                    _criticalSequence++;
            }
            PublishNetworkState();
            if (damage > 0f)
                DamageTaken?.Invoke(this, damage);
            return damage;
        }

        public override void Render()
        {
            // Heals worth showing (a green number); regeneration is not counted here.
            if (_shownHealTotal - _renderedHealTotal >= 1f)
            {
                float healed = _shownHealTotal - _renderedHealTotal;
                _renderedHealTotal = _shownHealTotal;
                Healed?.Invoke(healed);
            }

            if (_hitSequence == _renderedHitSequence)
                return;

            _renderedHitSequence = _hitSequence;
            float amount = Mathf.Max(0f, _hitDamageTotal - _renderedHitDamage);
            _renderedHitDamage = _hitDamageTotal;
            bool critical = _criticalSequence != _renderedCriticalSequence;
            _renderedCriticalSequence = _criticalSequence;
            Hit?.Invoke(amount, critical);
        }

        public float Heal(float amount)
        {
            if (!CanModifyResources() || amount <= 0f || IsDead)
                return 0f;

            float healedAmount = _health.Restore(amount);
            PublishNetworkState();
            return healedAmount;
        }

        /// <summary>Like <see cref="Heal"/>, and every peer shows the amount as a green number (life steal, potions).</summary>
        public float HealVisible(float amount)
        {
            float healedAmount = Heal(amount);
            if (healedAmount > 0f && _hasNetworkState)
                _shownHealTotal += healedAmount;
            return healedAmount;
        }

        public bool TrySpendMana(float amount)
        {
            if (!CanModifyResources() || amount < 0f || IsDead)
                return false;

            bool spent = _mana.TryConsume(amount);
            if (spent)
                PublishNetworkState();

            return spent;
        }

        public float RestoreMana(float amount)
        {
            if (!CanModifyResources() || amount <= 0f || IsDead)
                return 0f;

            float restoredAmount = _mana.Restore(amount);
            PublishNetworkState();
            return restoredAmount;
        }

        public bool TryRevive()
        {
            return TryRevive(1f);
        }

        /// <summary>Revives with a fraction of maximum health (state authority only).</summary>
        public bool TryRevive(float healthFraction)
        {
            if (!CanModifyResources() || !IsDead)
                return false;

            _health.SetCurrent(Mathf.Max(1f, _health.Maximum * Mathf.Clamp01(healthFraction)));
            SetDeadState(false);
            if (_hasNetworkState)
                _networkIsDead = false;
            PublishNetworkState();
            return true;
        }

        public void ResetResources()
        {
            if (!CanModifyResources())
                return;

            UpdateMaximumsFromStats();
            _health.Fill();
            _mana.Fill();
            SetDeadState(false);
            PublishNetworkState();
        }

        private void CacheReferences()
        {
            if (stats != null)
                return;

            PlayerController playerController = GetComponentInParent<PlayerController>();
            stats = playerController != null
                ? playerController.Stats
                : GetComponentInChildren<CharacterStats>(true);
        }

        private void CreateResourcePools()
        {
            _health ??= new CharacterResourcePool(CharacterStatRules.GetMaxHealth(stats));
            _mana ??= new CharacterResourcePool(CharacterStatRules.GetMaxMana(stats));
        }

        private void SubscribeToChanges()
        {
            if (_health != null)
                _health.Changed -= OnHealthChanged;
            if (_mana != null)
                _mana.Changed -= OnManaChanged;

            if (_health != null)
                _health.Changed += OnHealthChanged;
            if (_mana != null)
                _mana.Changed += OnManaChanged;

            if (!_subscribedToStats && stats != null)
            {
                stats.StatChanged += OnStatChanged;
                _subscribedToStats = true;
            }
        }

        private void OnHealthChanged(float previousValue, float currentValue)
        {
            HealthChanged?.Invoke(previousValue, currentValue);
        }

        private void OnManaChanged(float previousValue, float currentValue)
        {
            ManaChanged?.Invoke(previousValue, currentValue);
        }

        private void OnStatChanged(CharacterStatId statId)
        {
            if (statId != CharacterStatId.MaxHealth && statId != CharacterStatId.MaxMana)
                return;

            // Proxies follow the published maximums; only the authority derives them from stats.
            if (_hasNetworkState && !HasStateAuthority)
                return;

            UpdateMaximumsFromStats();
            PublishNetworkState();
        }

        /// <summary>
        /// Raising a maximum keeps the missing amount constant, so a +HP upgrade also heals by the same amount.
        /// </summary>
        private void UpdateMaximumsFromStats()
        {
            if (_health == null || _mana == null)
                return;

            SetMaximumKeepingMissing(_health, CharacterStatRules.GetMaxHealth(stats));
            SetMaximumKeepingMissing(_mana, CharacterStatRules.GetMaxMana(stats));
        }

        private static void SetMaximumKeepingMissing(CharacterResourcePool pool, float maximum)
        {
            float previousMaximum = pool.Maximum;
            float missing = Mathf.Max(0f, previousMaximum - pool.Current);
            pool.SetMaximum(maximum);
            if (maximum > previousMaximum && !pool.IsEmpty)
                pool.SetCurrent(Mathf.Max(0f, maximum - missing));
        }

        private void ApplyReplicatedValues()
        {
            _health.SetMaximum(_networkMaxHealth);
            _mana.SetMaximum(_networkMaxMana);
            _health.SetCurrent(_networkCurrentHealth);
            _mana.SetCurrent(_networkCurrentMana);
            if (_renderedDeadState != _networkIsDead)
            {
                _renderedDeadState = _networkIsDead;
                DeathChanged?.Invoke(_renderedDeadState);
            }
        }

        private void OnNetworkStateChanged()
        {
            if (_hasNetworkState && !HasStateAuthority)
                ApplyReplicatedValues();
        }

        private void SetDeadState(bool isDead)
        {
            if (_renderedDeadState == isDead)
                return;

            _renderedDeadState = isDead;
            DeathChanged?.Invoke(isDead);
        }

        private void PublishNetworkState()
        {
            if (!_hasNetworkState || !HasStateAuthority)
                return;

            _networkMaxHealth = _health.Maximum;
            _networkMaxMana = _mana.Maximum;
            _networkCurrentHealth = CurrentHealth;
            _networkCurrentMana = CurrentMana;
            _networkIsDead = _health.IsEmpty;
            _networkStateVersion++;
        }

        private bool CanModifyResources()
        {
            return !_hasNetworkState || HasStateAuthority;
        }
    }
}
