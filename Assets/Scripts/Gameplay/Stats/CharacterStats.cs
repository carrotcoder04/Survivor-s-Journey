using System;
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

        private void EnsureInitialized()
        {
            if (_runtimeSet != null)
                return;

            _runtimeSet = new CharacterStatSet(profile, CharacterStatDefaults.Get);
            _runtimeSet.Changed += OnRuntimeStatChanged;
        }

        private void OnRuntimeStatChanged(CharacterStatId statId)
        {
            StatChanged?.Invoke(statId);
        }
    }
}
