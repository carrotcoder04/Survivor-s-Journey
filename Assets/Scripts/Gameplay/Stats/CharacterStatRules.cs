using UnityEngine;

namespace Gameplay.Stats
{
    /// <summary>
    /// Applies domain rules to raw stat values without owning stat data or modifiers.
    /// </summary>
    public static class CharacterStatRules
    {
        public const float MaxDodgeRate = 0.6f;

        public static float GetMaxHealth(ICharacterStatReader stats)
        {
            return ReadNonNegative(stats, CharacterStatId.MaxHealth);
        }

        public static float GetMaxMana(ICharacterStatReader stats)
        {
            return ReadNonNegative(stats, CharacterStatId.MaxMana);
        }

        public static float GetAttack(ICharacterStatReader stats)
        {
            return ReadNonNegative(stats, CharacterStatId.Attack);
        }

        public static float GetDefense(ICharacterStatReader stats)
        {
            return ReadNonNegative(stats, CharacterStatId.Defense);
        }

        public static float GetCritRate(ICharacterStatReader stats)
        {
            return Mathf.Clamp01(ReadNonNegative(stats, CharacterStatId.CritRate));
        }

        public static float GetCritDamage(ICharacterStatReader stats)
        {
            return Mathf.Max(1f, ReadNonNegative(stats, CharacterStatId.CritDamage));
        }

        public static float GetAttackSpeed(ICharacterStatReader stats)
        {
            return Mathf.Max(0.01f, ReadNonNegative(stats, CharacterStatId.AttackSpeed));
        }

        public static float GetMoveSpeed(ICharacterStatReader stats)
        {
            return ReadNonNegative(stats, CharacterStatId.MoveSpeed);
        }

        public static float GetCooldownReduction(ICharacterStatReader stats)
        {
            return Mathf.Clamp01(ReadNonNegative(stats, CharacterStatId.CooldownReduction));
        }

        public static float GetSkillDamageMultiplier(ICharacterStatReader stats)
        {
            return ReadNonNegative(stats, CharacterStatId.SkillDamage);
        }

        public static float GetManaRegen(ICharacterStatReader stats)
        {
            return ReadNonNegative(stats, CharacterStatId.ManaRegen);
        }

        public static float GetHealthRegen(ICharacterStatReader stats)
        {
            return ReadNonNegative(stats, CharacterStatId.HealthRegen);
        }

        public static float GetLifeSteal(ICharacterStatReader stats)
        {
            return Mathf.Clamp01(ReadNonNegative(stats, CharacterStatId.LifeSteal));
        }

        /// <summary>Capped so stacking dodge gear never makes a character untouchable.</summary>
        public static float GetDodgeRate(ICharacterStatReader stats)
        {
            return Mathf.Min(MaxDodgeRate, ReadNonNegative(stats, CharacterStatId.DodgeRate));
        }

        public static float GetAttackInterval(ICharacterStatReader stats)
        {
            return 1f / GetAttackSpeed(stats);
        }

        public static float GetCooldownDuration(ICharacterStatReader stats, float baseCooldown)
        {
            if (!IsFinite(baseCooldown) || baseCooldown <= 0f)
                return 0f;

            return baseCooldown * (1f - GetCooldownReduction(stats));
        }

        public static float GetSkillDamage(ICharacterStatReader stats, float baseDamage)
        {
            return IsFinite(baseDamage)
                ? Mathf.Max(0f, baseDamage) * GetSkillDamageMultiplier(stats)
                : 0f;
        }

        private static float ReadNonNegative(ICharacterStatReader stats, CharacterStatId statId)
        {
            if (stats == null)
                return 0f;

            float value = stats.GetValue(statId);
            return IsFinite(value) ? Mathf.Max(0f, value) : 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
