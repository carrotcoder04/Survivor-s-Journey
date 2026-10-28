using System.Collections.Generic;
using Gameplay.Combat;
using NUnit.Framework;
using UnityEngine;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class DefendCoreRulesTests
    {
        private static readonly Vector2 Core = Vector2.zero;

        [Test]
        public void ChooseTarget_PlayerInsideAggro_ReturnsClosestPlayer()
        {
            List<Vector2> players = new List<Vector2> { new Vector2(0.9f, 0f), new Vector2(0.5f, 0f) };

            int target = EnemyTargetRules.ChooseTarget(Vector2.zero, new Vector2(3f, 0f), true, players, 1f);

            Assert.That(target, Is.EqualTo(1));
        }

        [Test]
        public void ChooseTarget_PlayerOutsideAggro_ReturnsCore()
        {
            List<Vector2> players = new List<Vector2> { new Vector2(1.5f, 0f) };

            int target = EnemyTargetRules.ChooseTarget(Vector2.zero, new Vector2(3f, 0f), true, players, 1f);

            Assert.That(target, Is.EqualTo(EnemyTargetRules.CoreTarget));
        }

        [Test]
        public void ChooseTarget_NoPlayersCoreDead_ReturnsNoTarget()
        {
            int target = EnemyTargetRules.ChooseTarget(Vector2.zero, Core, false, new List<Vector2>(), 1f);

            Assert.That(target, Is.EqualTo(EnemyTargetRules.NoTarget));
        }

        [Test]
        public void ChooseTarget_CoreDeadPlayerFar_ReturnsNoTarget()
        {
            List<Vector2> players = new List<Vector2> { new Vector2(5f, 0f) };

            int target = EnemyTargetRules.ChooseTarget(Vector2.zero, Core, false, players, 1f);

            Assert.That(target, Is.EqualTo(EnemyTargetRules.NoTarget));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void PickGates_ReturnsOneGatePerPlayer(int players)
        {
            for (int seed = 0; seed < 50; seed++)
            {
                int mask = SpawnGateRules.PickGates(players, new System.Random(seed));
                Assert.That(SpawnGateRules.CountGates(mask), Is.EqualTo(players), $"seed {seed}");
            }
        }

        [Test]
        public void PickGates_ClampsToRange()
        {
            Assert.That(SpawnGateRules.CountGates(SpawnGateRules.PickGates(0, new System.Random(1))), Is.EqualTo(1));
            Assert.That(SpawnGateRules.PickGates(7, new System.Random(1)), Is.EqualTo(0b1111));
        }

        [Test]
        public void PickGates_EveryGateCanBeChosen()
        {
            int union = 0;
            for (int seed = 0; seed < 200; seed++)
                union |= SpawnGateRules.PickGates(1, new System.Random(seed));

            Assert.That(union, Is.EqualTo(0b1111));
        }

        [Test]
        public void GetGates_ListsGatesInCompassOrder()
        {
            List<SpawnGate> gates = new List<SpawnGate>();

            SpawnGateRules.GetGates(0b1010, gates);

            Assert.That(gates, Is.EqualTo(new[] { SpawnGate.East, SpawnGate.West }));
        }

        [Test]
        public void GetGatePosition_FourDirections()
        {
            Vector2 center = new Vector2(1f, 1f);

            Assert.That(SpawnGateRules.GetGatePosition(SpawnGate.North, center, 3f), Is.EqualTo(new Vector2(1f, 4f)));
            Assert.That(SpawnGateRules.GetGatePosition(SpawnGate.East, center, 3f), Is.EqualTo(new Vector2(4f, 1f)));
            Assert.That(SpawnGateRules.GetGatePosition(SpawnGate.South, center, 3f), Is.EqualTo(new Vector2(1f, -2f)));
            Assert.That(SpawnGateRules.GetGatePosition(SpawnGate.West, center, 3f), Is.EqualTo(new Vector2(-2f, 1f)));
        }

        [Test]
        public void CanUseSelected_InRange_True()
        {
            Assert.That(AttackTargetRules.CanUseSelected(true, true, true, 0.04f, 0.3f), Is.True);
        }

        [Test]
        public void CanUseSelected_OutOfRange_False()
        {
            Assert.That(AttackTargetRules.CanUseSelected(true, true, true, 0.25f, 0.3f), Is.False);
        }

        [Test]
        public void CanUseSelected_Dead_False()
        {
            Assert.That(AttackTargetRules.CanUseSelected(true, false, true, 0.04f, 0.3f), Is.False);
        }

        [Test]
        public void CanUseSelected_Missing_False()
        {
            Assert.That(AttackTargetRules.CanUseSelected(false, true, true, 0.04f, 0.3f), Is.False);
        }

        [Test]
        public void CanUseSelected_Friendly_False()
        {
            Assert.That(AttackTargetRules.CanUseSelected(true, true, false, 0.04f, 0.3f), Is.False);
        }
    }
}
