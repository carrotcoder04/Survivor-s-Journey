using Gameplay.Combat;
using NUnit.Framework;
using UnityEngine;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class AutoBattleRulesTests
    {
        [Test]
        public void ChooseSkillSlot_PrefersHighestCastableSkill()
        {
            // Slot 0 = basic attack (never chosen here), 1..4 = skills.
            Assert.That(AutoBattleRules.ChooseSkillSlot(new[] { true, true, false, true, false }), Is.EqualTo(3));
        }

        [Test]
        public void ChooseSkillSlot_NothingCastable_MinusOne()
        {
            Assert.That(AutoBattleRules.ChooseSkillSlot(new[] { true, false, false, false, false }), Is.EqualTo(-1));
        }

        [Test]
        public void AimToward_DirectionalSkill_Normalized()
        {
            Vector2 aim = AutoBattleRules.AimToward(new Vector2(0f, 3f), 0f);

            Assert.That(aim.x, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(aim.y, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void AimToward_GroundSkill_DistanceAsFractionOfRange()
        {
            Vector2 near = AutoBattleRules.AimToward(new Vector2(0.5f, 0f), 1f);
            Vector2 far = AutoBattleRules.AimToward(new Vector2(4f, 0f), 1f);

            Assert.That(near.x, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(far.magnitude, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void TurnToward_StepsByMaxDegrees_ThenReachesTarget()
        {
            Vector2 step = AutoBattleRules.TurnToward(Vector2.right, Vector2.up, 30f);
            Vector2 done = AutoBattleRules.TurnToward(Vector2.right, Vector2.up, 120f);

            Assert.That(Vector2.SignedAngle(Vector2.right, step), Is.EqualTo(30f).Within(0.01f));
            Assert.That(step.magnitude, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(done, Is.EqualTo(Vector2.up));
        }

        [Test]
        public void TurnToward_TurnsTheShortWay()
        {
            Vector2 step = AutoBattleRules.TurnToward(Vector2.right, new Vector2(0f, -1f), 10f);

            Assert.That(Vector2.SignedAngle(Vector2.right, step), Is.EqualTo(-10f).Within(0.01f));
        }

        [Test]
        public void ChaseMove_OutOfReach_MovesToward_InReach_Stops()
        {
            Vector2 chase = AutoBattleRules.ChaseMove(new Vector2(5f, 0f), 2f);

            Assert.That(chase.x, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(AutoBattleRules.ChaseMove(new Vector2(1.5f, 0f), 2f), Is.EqualTo(Vector2.zero));
        }
    }
}
