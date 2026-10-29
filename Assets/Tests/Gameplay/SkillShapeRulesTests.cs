using System.Collections.Generic;
using Gameplay.Combat;
using NUnit.Framework;
using UnityEngine;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class SkillShapeRulesTests
    {
        [Test]
        public void IsInCone_InsideAngleAndRadius_True()
        {
            Assert.That(SkillShapeRules.IsInCone(Vector2.zero, Vector2.right, new Vector2(0.5f, 0.2f), 0.6f, 120f), Is.True);
        }

        [Test]
        public void IsInCone_BehindCaster_False()
        {
            Assert.That(SkillShapeRules.IsInCone(Vector2.zero, Vector2.right, new Vector2(-0.3f, 0f), 0.6f, 120f), Is.False);
        }

        [Test]
        public void IsInCone_BeyondRadius_False()
        {
            Assert.That(SkillShapeRules.IsInCone(Vector2.zero, Vector2.right, new Vector2(0.7f, 0f), 0.6f, 120f), Is.False);
        }

        [Test]
        public void IsInLine_OnLineWithinWidth_True()
        {
            Assert.That(SkillShapeRules.IsInLine(Vector2.zero, Vector2.up, new Vector2(0.1f, 2f), 3f, 0.3f), Is.True);
        }

        [Test]
        public void IsInLine_PastLengthOrBehind_False()
        {
            Assert.That(SkillShapeRules.IsInLine(Vector2.zero, Vector2.up, new Vector2(0f, 3.2f), 3f, 0.3f), Is.False);
            Assert.That(SkillShapeRules.IsInLine(Vector2.zero, Vector2.up, new Vector2(0f, -0.2f), 3f, 0.3f), Is.False);
        }

        [Test]
        public void AimAngle_DegreesCounterClockwiseFromRight()
        {
            Assert.That(SkillShapeRules.AimAngle(Vector2.up), Is.EqualTo(90f).Within(1e-4f));
            Assert.That(SkillShapeRules.AimAngle(Vector2.left), Is.EqualTo(180f).Within(1e-4f));
            Assert.That(SkillShapeRules.AimAngle(Vector2.zero), Is.EqualTo(0f));
        }

        [Test]
        public void NextBounceTarget_SkipsAlreadyHitAndOutOfRange()
        {
            var candidates = new List<Vector2> { new Vector2(0.2f, 0f), new Vector2(0.5f, 0f), new Vector2(3f, 0f) };
            var hit = new List<bool> { true, false, false };

            Assert.That(SkillShapeRules.NextBounceTarget(Vector2.zero, candidates, hit, 1f), Is.EqualTo(1));

            hit[1] = true;
            Assert.That(SkillShapeRules.NextBounceTarget(Vector2.zero, candidates, hit, 1f), Is.EqualTo(-1));
        }
    }
}
