using System.Collections.Generic;
using Gameplay.Combat;
using Gameplay.Stats;
using NUnit.Framework;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class CombatDamageCalculatorTests
    {
        [Test]
        public void CalculateSkill_UsesDeterministicCriticalRoll()
        {
            var attacker = new TestStats(
                (CharacterStatId.SkillDamage, 1.5f),
                (CharacterStatId.CritRate, 0.5f),
                (CharacterStatId.CritDamage, 2f));
            var defender = new TestStats((CharacterStatId.Defense, 5f));

            DamageResult nonCritical = CombatDamageCalculator.CalculateSkill(
                attacker,
                defender,
                30f,
                0.5f);
            DamageResult critical = CombatDamageCalculator.CalculateSkill(
                attacker,
                defender,
                30f,
                0.49f);

            Assert.That(nonCritical.IsCritical, Is.False);
            Assert.That(nonCritical.Amount, Is.EqualTo(40f).Within(0.001f));
            Assert.That(critical.IsCritical, Is.True);
            Assert.That(critical.Amount, Is.EqualTo(85f).Within(0.001f));
        }

        [Test]
        public void CalculateBasicAttack_HighDefenseStillLetsMinimumThrough()
        {
            var attacker = new TestStats(
                (CharacterStatId.Attack, 5f),
                (CharacterStatId.CritRate, 0f));
            var defender = new TestStats((CharacterStatId.Defense, 100f));

            DamageResult result = CombatDamageCalculator.CalculateBasicAttack(
                attacker,
                defender,
                0.99f);

            Assert.That(result.Amount, Is.EqualTo(5f * CombatDamageCalculator.MinimumDamageFraction).Within(0.001f));
            Assert.That(result.IsCritical, Is.False);
        }

        private sealed class TestStats : ICharacterStatReader
        {
            private readonly Dictionary<CharacterStatId, float> _values;

            public TestStats(params (CharacterStatId Id, float Value)[] values)
            {
                _values = new Dictionary<CharacterStatId, float>();
                foreach ((CharacterStatId id, float value) in values)
                    _values[id] = value;
            }

            public float GetValue(CharacterStatId statId)
            {
                return _values.TryGetValue(statId, out float value) ? value : 0f;
            }
        }
    }
}
