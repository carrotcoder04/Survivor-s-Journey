using System;
using Fusion;
using Gameplay.Resources;
using Gameplay.Stats;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Owns authoritative HP/MP mutations and publishes one versioned network snapshot.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterVitals : NetworkBehaviour
    {
        [SerializeField] private CharacterStats stats;

        [Networked]
        private float _networkCurrentHealth { get; set; }

        [Networked]
        private float _networkCurrentMana { get; set; }

        [Networked]
        private NetworkBool _networkIsDead { get; set; }

        [Networked, OnChangedRender(nameof(OnNetworkStateChanged))]
        private int _networkStateVersion { get; set; }

        private CharacterResourcePool _health;
        private CharacterResourcePool _mana;
        private bool _hasNetworkState;
        private bool _subscribedToStats;
        private bool _renderedDeadState;

        public CharacterStats Stats => stats;
        public ICharacterResourceReader Health => _health;
        public ICharacterResourceReader Mana => _mana;
        public float MaxHealth => CharacterStatRules.GetMaxHealth(stats);
        public float MaxMana => CharacterStatRules.GetMaxMana(stats);
        public float CurrentHealth => _health != null ? _health.Current : 0f;
        public float CurrentMana => _mana != null ? _mana.Current : 0f;
        public float HealthRatio => _health != null ? _health.Ratio : 0f;
        public float ManaRatio => _mana != null ? _mana.Ratio : 0f;
        public bool IsDead => _hasNetworkState ? _networkIsDead : _health == null || _health.IsEmpty;

        public event Action<float, float> HealthChanged;
        public event Action<float, float> ManaChanged;
        public event Action<bool> DeathChanged;

        private void Awake()
        {
            CacheReferences();
            CreateResourcePools();
            SubscribeToChanges();
            UpdateMaximums();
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
            UpdateMaximums();
            _hasNetworkState = true;

            if (HasStateAuthority)
            {
                _networkIsDead = _health.IsEmpty;
                PublishNetworkState();
            }
            else
            {
                ApplyReplicatedValues();
            }
        }

        public float ApplyDamage(float amount)
        {
            if (!CanModifyResources() || amount <= 0f || IsDead)
                return 0f;

            float damage = _health.Decrease(amount);
            if (_health.IsEmpty)
                SetDeadState(true);

            PublishNetworkState();
            return damage;
        }

        public float Heal(float amount)
        {
            if (!CanModifyResources() || amount <= 0f || IsDead)
                return 0f;

            float healedAmount = _health.Restore(amount);
            PublishNetworkState();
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
            if (!CanModifyResources() || !IsDead)
                return false;

            _health.Fill();
            SetDeadState(false);
            PublishNetworkState();
            return true;
        }

        public void ResetResources()
        {
            if (!CanModifyResources())
                return;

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
            _health ??= new CharacterResourcePool(MaxHealth);
            _mana ??= new CharacterResourcePool(MaxMana);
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

            UpdateMaximums();
            PublishNetworkState();
        }

        private void UpdateMaximums()
        {
            if (_health == null || _mana == null)
                return;

            _health.SetMaximum(MaxHealth);
            _mana.SetMaximum(MaxMana);
        }

        private void ApplyReplicatedValues()
        {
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
            bool wasDead = IsDead;

            if (wasDead != isDead)
            {
                _renderedDeadState = isDead;
                DeathChanged?.Invoke(isDead);
            }
        }

        private void PublishNetworkState()
        {
            if (!_hasNetworkState || !HasStateAuthority)
                return;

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
