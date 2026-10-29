using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Stats
{
    /// <summary>
    /// Scene-facing stat façade. Gameplay systems read effective values here and
    /// do not need to know whether a value comes from a profile or a modifier.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterStats : MonoBehaviour, ICharacterStatReader
    {
        [SerializeField] private CharacterStatProfile profile;

        private CharacterStatSet _runtimeSet;
        private BaseValueProvider _baseValues;

        public CharacterStatProfile Profile => profile;

        public event Action<CharacterStatId> StatChanged;

        public float MaxHealth => CharacterStatRules.GetMaxHealth(this);
        public float MaxMana => CharacterStatRules.GetMaxMana(this);
        public float Attack => CharacterStatRules.GetAttack(this);
        public float Defense => CharacterStatRules.GetDefense(this);
        public float CritRate => CharacterStatRules.GetCritRate(this);
        public float CritDamage => CharacterStatRules.GetCritDamage(this);
        public float AttackSpeed => CharacterStatRules.GetAttackSpeed(this);
        public float MoveSpeed => CharacterStatRules.GetMoveSpeed(this);
        public float CooldownReduction => CharacterStatRules.GetCooldownReduction(this);
        public float SkillDamageMultiplier => CharacterStatRules.GetSkillDamageMultiplier(this);
        public float HealthRegen => CharacterStatRules.GetHealthRegen(this);
        public float LifeSteal => CharacterStatRules.GetLifeSteal(this);
        public float DodgeRate => CharacterStatRules.GetDodgeRate(this);

        private void Awake()
        {
            EnsureInitialized();
        }

        public float GetValue(CharacterStatId statId)
        {
            EnsureInitialized();
            return _runtimeSet.GetValue(statId);
        }

        public CharacterStatModifier AddModifier(
            CharacterStatId statId,
            float value,
            StatModifierOperation operation,
            string sourceId = null)
        {
            var modifier = new CharacterStatModifier(statId, value, operation, sourceId);
            EnsureInitialized();
            _runtimeSet.AddModifier(modifier);
            return modifier;
        }

        public bool RemoveModifier(CharacterStatModifier modifier)
        {
            EnsureInitialized();
            return _runtimeSet.RemoveModifier(modifier);
        }

        public int RemoveModifiersFromSource(string sourceId)
        {
            EnsureInitialized();
            return _runtimeSet.RemoveModifiersFromSource(sourceId);
        }

        /// <summary>
        /// Thay chỉ số gốc lấy từ <see cref="Profile"/> bằng chỉ số backend gửi (gốc + trang bị). Stat không có trong
        /// <paramref name="values"/> vẫn lấy từ profile; modifier trong trận vẫn cộng lên trên.
        /// Gọi trên mọi máy (server và client) để chỉ số giống nhau, xem PlayerServerStats.
        /// </summary>
        public void SetBaseValues(IReadOnlyDictionary<CharacterStatId, float> values)
        {
            EnsureInitialized();
            _baseValues.Overrides.Clear();
            if (values != null)
            {
                foreach (var pair in values)
                    _baseValues.Overrides[pair.Key] = pair.Value;
            }

            RaiseAllChanged();
        }

        /// <summary>Bỏ chỉ số backend, quay về dùng <see cref="Profile"/>.</summary>
        public void ClearBaseValues()
        {
            EnsureInitialized();
            if (_baseValues.Overrides.Count == 0)
                return;

            _baseValues.Overrides.Clear();
            RaiseAllChanged();
        }

        private void EnsureInitialized()
        {
            if (_runtimeSet != null)
                return;

            _baseValues = new BaseValueProvider(profile);
            _runtimeSet = new CharacterStatSet(_baseValues, CharacterStatDefaults.Get);
            _runtimeSet.Changed += OnRuntimeStatChanged;
        }

        private void OnRuntimeStatChanged(CharacterStatId statId)
        {
            StatChanged?.Invoke(statId);
        }

        private void RaiseAllChanged()
        {
            _runtimeSet.InvalidateAll();
            foreach (CharacterStatId statId in Enum.GetValues(typeof(CharacterStatId)))
                StatChanged?.Invoke(statId);
        }

        /// <summary>Chỉ số gốc: giá trị đã SetBaseValues trước, không có thì lấy từ profile.</summary>
        private sealed class BaseValueProvider : ICharacterStatBaseValueProvider
        {
            private readonly CharacterStatProfile _profile;

            public BaseValueProvider(CharacterStatProfile profile)
            {
                _profile = profile;
            }

            public Dictionary<CharacterStatId, float> Overrides { get; } = new Dictionary<CharacterStatId, float>();

            public bool TryGetBaseValue(CharacterStatId statId, out float value)
            {
                if (Overrides.TryGetValue(statId, out value))
                    return true;

                if (_profile != null)
                    return _profile.TryGetBaseValue(statId, out value);

                value = 0f;
                return false;
            }
        }
    }
}
