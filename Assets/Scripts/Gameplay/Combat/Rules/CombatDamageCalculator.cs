using Gameplay.Stats;
using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>
    /// Centralized combat formulas for attack, skill, critical, and defense values.
    /// The caller decides when and where to apply the returned damage.
    /// </summary>
    public static class CombatDamageCalculator
    {
        public static DamageResult CalculateBasicAttack(
            ICharacterStatReader attacker,
            ICharacterStatReader defender,
            float criticalRoll)
        {
            if (attacker == null)
                return new DamageResult(0f, false);

            return Calculate(
                attacker,
                defender,
                CharacterStatRules.GetAttack(attacker),
                Mathf.Clamp01(criticalRoll));
        }

        public static DamageResult CalculateSkill(
            ICharacterStatReader attacker,
            ICharacterStatReader defender,
            float baseSkillDamage,
            float criticalRoll)
        {
            if (attacker == null)
                return new DamageResult(0f, false);

            return Calculate(
                attacker,
                defender,
                CharacterStatRules.GetSkillDamage(attacker, baseSkillDamage),
                Mathf.Clamp01(criticalRoll));
        }

        private static DamageResult Calculate(
            ICharacterStatReader attacker,
            ICharacterStatReader defender,
            float baseDamage,
            float criticalRoll)
        {
            bool isCritical = criticalRoll < CharacterStatRules.GetCritRate(attacker);
            float criticalMultiplier = isCritical
                ? CharacterStatRules.GetCritDamage(attacker)
                : 1f;
            float damage = Mathf.Max(0f, baseDamage) * criticalMultiplier;

            if (defender != null)
                damage = Mathf.Max(0f, damage - CharacterStatRules.GetDefense(defender));

            return new DamageResult(damage, isCritical);
        }
    }
}
