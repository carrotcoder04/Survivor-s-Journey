using System;
using Fusion;
using Gameplay.Resources;
using Gameplay.Stats;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Coordinates a character's HP/MP pools and synchronizes their mutable values.
    /// Resource arithmetic lives in CharacterResourcePool.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterVitals : NetworkBehaviour
    {
        [SerializeField] private CharacterStats stats;

        [Networked]
        private float _networkCurrentHealth { get; set; }

        [Networked]
        private float _networkCurrentMana { get; set; }

        private CharacterResourcePool _health;
        private CharacterResourcePool _mana;
        private bool _hasNetworkState;

        public CharacterStats Stats => stats;
        public ICharacterResourceReader Health => _health;
        public ICharacterResourceReader Mana => _mana;
        public float MaxHealth => CharacterStatRules.GetMaxHealth(stats);
        public float MaxMana => CharacterStatRules.GetMaxMana(stats);
        public float CurrentHealth => _health != null ? _health.Current : 0f;
        public float CurrentMana => _mana != null ? _mana.Current : 0f;
        public float HealthRatio => _health != null ? _health.Ratio : 0f;
        public float ManaRatio => _mana != null ? _mana.Ratio : 0f;
        public bool IsDead => _health == null || _health.IsEmpty;

        public event Action<float, float> HealthChanged;
        public event Action<float, float> ManaChanged;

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
            if (stats != null)
                stats.StatChanged -= OnStatChanged;
        }

        public override void Spawned()
        {
            CacheReferences();
            CreateResourcePools();
            UpdateMaximums();
            _hasNetworkState = true;

            if (HasStateAuthority)
            {
                _networkCurrentHealth = CurrentHealth;
                _networkCurrentMana = CurrentMana;
            }
            else
            {
                ApplyReplicatedValues();
            }
        }

        private void Update()
        {
            UpdateMaximums();

            if (_hasNetworkState && !HasStateAuthority)
                ApplyReplicatedValues();
        }

        public float ApplyDamage(float amount)
        {
            if (!CanModifyResources() || amount <= 0f || IsDead)
                return 0f;

            float damage = _health.Decrease(amount);
            PublishResourceValues();
            return damage;
        }

        public float Heal(float amount)
        {
            if (!CanModifyResources() || amount <= 0f || IsDead)
                return 0f;

            float healedAmount = _health.Restore(amount);
            PublishResourceValues();
            return healedAmount;
        }

        public bool TrySpendMana(float amount)
        {
            if (!CanModifyResources() || amount < 0f)
                return false;

            bool spent = _mana.TryConsume(amount);
            if (spent)
                PublishResourceValues();

            return spent;
        }

        public float RestoreMana(float amount)
        {
            if (!CanModifyResources() || amount <= 0f)
                return 0f;

            float restoredAmount = _mana.Restore(amount);
            PublishResourceValues();
            return restoredAmount;
        }

        public void ResetResources()
        {
            if (!CanModifyResources())
                return;

            _health.Fill();
            _mana.Fill();
            PublishResourceValues();
        }

        private void CacheReferences()
        {
            if (stats == null)
            {
                var playerController = GetComponentInParent<PlayerController>();
                stats = playerController != null
                    ? playerController.Stats
                    : GetComponentInChildren<CharacterStats>(true);
            }
        }

        private void CreateResourcePools()
        {
            if (_health != null && _mana != null)
                return;

            _health = new CharacterResourcePool(MaxHealth);
            _mana = new CharacterResourcePool(MaxMana);
        }

        private void SubscribeToChanges()
        {
            _health.Changed += OnHealthChanged;
            _mana.Changed += OnManaChanged;
            if (stats != null)
                stats.StatChanged += OnStatChanged;
        }

        private void OnHealthChanged(float previousValue, float currentValue)
        {
            HealthChanged?.Invoke(previousValue, currentValue);
            PublishResourceValues();
        }

        private void OnManaChanged(float previousValue, float currentValue)
        {
            ManaChanged?.Invoke(previousValue, currentValue);
            PublishResourceValues();
        }

        private void OnStatChanged(CharacterStatId statId)
        {
            if (statId == CharacterStatId.MaxHealth || statId == CharacterStatId.MaxMana)
                UpdateMaximums();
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
        }

        private void PublishResourceValues()
        {
            if (!_hasNetworkState || !HasStateAuthority)
                return;

            _networkCurrentHealth = CurrentHealth;
            _networkCurrentMana = CurrentMana;
        }

        private bool CanModifyResources()
        {
            return !_hasNetworkState || HasStateAuthority;
        }
    }
}
