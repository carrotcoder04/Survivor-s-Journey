using Gameplay.Stats;
using NUnit.Framework;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class CharacterStatSetTests
    {
        [Test]
        public void GetValue_CachesBaseValueUntilTheStatChanges()
        {
            var provider = new CountingBaseValueProvider(100f);
            var statSet = new CharacterStatSet(provider, _ => 0f);

            Assert.That(statSet.GetValue(CharacterStatId.Attack), Is.EqualTo(100f));
            Assert.That(statSet.GetValue(CharacterStatId.Attack), Is.EqualTo(100f));
            Assert.That(provider.ReadCount, Is.EqualTo(1));

            statSet.AddModifier(new CharacterStatModifier(
                CharacterStatId.Attack,
                25f,
                StatModifierOperation.Flat));

            Assert.That(statSet.GetValue(CharacterStatId.Attack), Is.EqualTo(125f));
            Assert.That(provider.ReadCount, Is.EqualTo(2));
        }

        [Test]
        public void GetValue_AppliesFlatAdditiveAndMultiplicativeModifiers()
        {
            var statSet = new CharacterStatSet(new ConstantBaseValueProvider(100f), _ => 0f);
            statSet.AddModifier(new CharacterStatModifier(
                CharacterStatId.Attack,
                20f,
                StatModifierOperation.Flat));
            statSet.AddModifier(new CharacterStatModifier(
                CharacterStatId.Attack,
                0.25f,
                StatModifierOperation.AdditivePercent));
            statSet.AddModifier(new CharacterStatModifier(
                CharacterStatId.Attack,
                1.1f,
                StatModifierOperation.Multiplicative));

            Assert.That(statSet.GetValue(CharacterStatId.Attack), Is.EqualTo(165f).Within(0.001f));
        }

        [Test]
        public void RemoveModifiersFromSource_InvalidatesEveryAffectedStat()
        {
            var statSet = new CharacterStatSet(new ConstantBaseValueProvider(10f), _ => 0f);
            statSet.AddModifier(new CharacterStatModifier(
                CharacterStatId.Attack,
                5f,
                StatModifierOperation.Flat,
                "buff"));
            statSet.AddModifier(new CharacterStatModifier(
                CharacterStatId.Defense,
                7f,
                StatModifierOperation.Flat,
                "buff"));

            Assert.That(statSet.GetValue(CharacterStatId.Attack), Is.EqualTo(15f));
            Assert.That(statSet.GetValue(CharacterStatId.Defense), Is.EqualTo(17f));

            Assert.That(statSet.RemoveModifiersFromSource("buff"), Is.EqualTo(2));
            Assert.That(statSet.GetValue(CharacterStatId.Attack), Is.EqualTo(10f));
            Assert.That(statSet.GetValue(CharacterStatId.Defense), Is.EqualTo(10f));
        }

        private sealed class ConstantBaseValueProvider : ICharacterStatBaseValueProvider
        {
            private readonly float _value;

            public ConstantBaseValueProvider(float value)
            {
                _value = value;
            }

            public bool TryGetBaseValue(CharacterStatId statId, out float value)
            {
                value = _value;
                return true;
            }
        }

        private sealed class CountingBaseValueProvider : ICharacterStatBaseValueProvider
        {
            private readonly float _value;

            public int ReadCount { get; private set; }

            public CountingBaseValueProvider(float value)
            {
                _value = value;
            }

            public bool TryGetBaseValue(CharacterStatId statId, out float value)
            {
                ReadCount++;
                value = _value;
                return true;
            }
        }
    }
}
