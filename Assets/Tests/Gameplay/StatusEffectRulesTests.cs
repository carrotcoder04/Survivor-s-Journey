using Gameplay.Combat;
using NUnit.Framework;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class StatusEffectRulesTests
    {
        [Test]
        public void AdjustForTier_BossImmuneToStunKnockbackPull()
        {
            foreach (StatusEffectType type in new[] { StatusEffectType.Stun, StatusEffectType.Knockback, StatusEffectType.Pull })
                Assert.That(StatusEffectRules.AdjustForTier(type, 1f, true, out _), Is.False, type.ToString());
        }

        [Test]
        public void AdjustForTier_BossSlowHalvedTauntKept()
        {
            Assert.That(StatusEffectRules.AdjustForTier(StatusEffectType.Slow, 0.4f, true, out float slow), Is.True);
            Assert.That(slow, Is.EqualTo(0.2f).Within(1e-5f));
            Assert.That(StatusEffectRules.AdjustForTier(StatusEffectType.Taunt, 0f, true, out _), Is.True);
        }

        [Test]
        public void AdjustForTier_NormalUnchanged()
        {
            Assert.That(StatusEffectRules.AdjustForTier(StatusEffectType.Stun, 1f, false, out float magnitude), Is.True);
            Assert.That(magnitude, Is.EqualTo(1f));
        }

        [Test]
        public void Merge_KeepsStrongerMagnitudeAndLongerTime()
        {
            StatusEffectRules.Merge(0.5f, 0.5f, 0.3f, 2f, out float magnitude, out float remaining);

            Assert.That(magnitude, Is.EqualTo(0.5f));
            Assert.That(remaining, Is.EqualTo(2f));
        }

        [Test]
        public void AbsorbWithShield_ShieldBiggerThanDamage()
        {
            Assert.That(StatusEffectRules.AbsorbWithShield(30f, 50f, out float left), Is.EqualTo(0f));
            Assert.That(left, Is.EqualTo(20f));
        }

        [Test]
        public void AbsorbWithShield_DamageBiggerThanShield()
        {
            Assert.That(StatusEffectRules.AbsorbWithShield(80f, 50f, out float left), Is.EqualTo(30f));
            Assert.That(left, Is.EqualTo(0f));
        }

        [Test]
        public void ApplyIncomingDamage_ReductionThenShield()
        {
            Assert.That(StatusEffectRules.ApplyIncomingDamage(100f, 0.3f, 50f, out float left), Is.EqualTo(20f).Within(1e-4f));
            Assert.That(left, Is.EqualTo(0f));
        }

        [Test]
        public void SlowMultiplier_ClampsAtNinetyPercent()
        {
            Assert.That(StatusEffectRules.SlowMultiplier(2f), Is.EqualTo(0.1f).Within(1e-5f));
        }

        [Test]
        public void IsInstant_KnockbackPullHeal()
        {
            Assert.That(StatusEffectRules.IsInstant(StatusEffectType.Knockback), Is.True);
            Assert.That(StatusEffectRules.IsInstant(StatusEffectType.Pull), Is.True);
            Assert.That(StatusEffectRules.IsInstant(StatusEffectType.Heal), Is.True);
            Assert.That(StatusEffectRules.IsInstant(StatusEffectType.Slow), Is.False);
        }
    }
}
