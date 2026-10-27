using Gameplay.Combat;
using NUnit.Framework;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class SkillCooldownFormatTests
    {
        [TestCase(0f, "")]
        [TestCase(0.05f, "")]
        [TestCase(0.06f, "0.1")]
        [TestCase(0.55f, "0.6")]
        [TestCase(0.9f, "0.9")]
        [TestCase(0.95f, "1")]
        [TestCase(1f, "1")]
        [TestCase(1.01f, "2")]
        [TestCase(2.6f, "3")]
        public void Format_MatchesRefStyle(float seconds, string expected)
        {
            Assert.That(SkillCooldownFormat.Format(seconds), Is.EqualTo(expected));
        }
    }
}
