using Gameplay.Combat;
using NUnit.Framework;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class PotionRulesTests
    {
        [Test]
        public void CanUse_WithStockReadyAliveDuringGameplay_True()
        {
            Assert.That(PotionRules.CanUse(3, true, false, true), Is.True);
        }

        [Test]
        public void CanUse_OutOfStock_False()
        {
            Assert.That(PotionRules.CanUse(0, true, false, true), Is.False);
        }

        [Test]
        public void CanUse_OnCooldownDeadOrPaused_False()
        {
            Assert.That(PotionRules.CanUse(3, false, false, true), Is.False);
            Assert.That(PotionRules.CanUse(3, true, true, true), Is.False);
            Assert.That(PotionRules.CanUse(3, true, false, false), Is.False);
        }

        [Test]
        public void CooldownFill_RemainingOverDuration_ClampedZeroToOne()
        {
            Assert.That(PotionRules.CooldownFill(2.5f, 5f), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(PotionRules.CooldownFill(7f, 5f), Is.EqualTo(1f));
            Assert.That(PotionRules.CooldownFill(1f, 0f), Is.EqualTo(0f));
        }
    }
}
