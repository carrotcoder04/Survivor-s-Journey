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
            ICharacterStatReader defender)
        {
            if (attacker == null)
                return new DamageResult(0f, false);

            return Calculate(attacker, defender, CharacterStatRules.GetAttack(attacker));
        }

        public static DamageResult CalculateSkill(
            ICharacterStatReader attacker,
            ICharacterStatReader defender,
            float baseSkillDamage)
        {
            if (attacker == null)
                return new DamageResult(0f, false);

            return Calculate(
                attacker,
                defender,
                CharacterStatRules.GetSkillDamage(attacker, baseSkillDamage));
        }

        private static DamageResult Calculate(
            ICharacterStatReader attacker,
            ICharacterStatReader defender,
            float baseDamage)
        {
            bool isCritical = Random.value <= CharacterStatRules.GetCritRate(attacker);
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
