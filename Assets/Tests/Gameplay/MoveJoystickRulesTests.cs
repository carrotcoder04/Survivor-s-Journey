using Gameplay.Combat;
using NUnit.Framework;
using UnityEngine;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class MoveJoystickRulesTests
    {
        [Test]
        public void ToMove_InsideDeadZone_Zero()
        {
            Assert.That(MoveJoystickRules.ToMove(new Vector2(5f, 0f), 100f, 0.1f), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void ToMove_HalfwayRight_HalfStrength()
        {
            Vector2 move = MoveJoystickRules.ToMove(new Vector2(50f, 0f), 100f, 0.1f);

            Assert.That(move.x, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(move.y, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void ToMove_BeyondRadius_ClampedToOne()
        {
            Vector2 move = MoveJoystickRules.ToMove(new Vector2(0f, -300f), 100f, 0.1f);

            Assert.That(move.magnitude, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(move.y, Is.LessThan(0f));
        }

        [Test]
        public void KnobOffset_ClampedToRadius()
        {
            Assert.That(MoveJoystickRules.KnobOffset(new Vector2(300f, 400f), 100f).magnitude, Is.EqualTo(100f).Within(1e-3f));
        }
    }
}
