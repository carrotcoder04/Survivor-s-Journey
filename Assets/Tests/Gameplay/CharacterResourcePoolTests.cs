using Gameplay.Resources;
using NUnit.Framework;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class CharacterResourcePoolTests
    {
        [Test]
        public void Constructor_StartsAtMaximum()
        {
            var pool = new CharacterResourcePool(100f);

            Assert.That(pool.Maximum, Is.EqualTo(100f));
            Assert.That(pool.Current, Is.EqualTo(100f));
            Assert.That(pool.Ratio, Is.EqualTo(1f));
        }

        [Test]
        public void TryConsume_RejectsOverspendingAndClampsValues()
        {
            var pool = new CharacterResourcePool(50f);

            Assert.That(pool.TryConsume(60f), Is.False);
            Assert.That(pool.Current, Is.EqualTo(50f));
            Assert.That(pool.TryConsume(20f), Is.True);
            Assert.That(pool.Current, Is.EqualTo(30f));
        }

        [Test]
        public void DecreaseAndRestore_ClampToResourceBounds()
        {
            var pool = new CharacterResourcePool(100f);

            Assert.That(pool.Decrease(150f), Is.EqualTo(100f));
            Assert.That(pool.IsEmpty, Is.True);
            Assert.That(pool.Restore(25f), Is.EqualTo(25f));
            Assert.That(pool.Current, Is.EqualTo(25f));
            Assert.That(pool.Restore(100f), Is.EqualTo(75f));
            Assert.That(pool.Current, Is.EqualTo(100f));
        }

        [Test]
        public void SetMaximum_ClampsCurrentWithoutExceedingNewMaximum()
        {
            var pool = new CharacterResourcePool(100f);
            pool.Decrease(10f);

            pool.SetMaximum(50f);

            Assert.That(pool.Maximum, Is.EqualTo(50f));
            Assert.That(pool.Current, Is.EqualTo(50f));
        }
    }
}
