using System.Collections.Generic;
using System.Linq;
using Gameplay.Progression;
using NUnit.Framework;

namespace SurvivorJourney.Tests.Gameplay
{
    public sealed class ProgressionRulesTests
    {
        private static readonly SkillUnlockSchedule Schedule = SkillUnlockSchedule.Default;

        [Test]
        public void TeamExperience_CarriesOverflowAcrossSeveralLevels()
        {
            TeamExperienceCurve curve = new TeamExperienceCurve(50, 2f, 20);

            TeamExperienceResult result = TeamExperienceRules.Add(curve, 1, 40, 70 + 100);

            // 40 + 170 = 210: 50 to reach Lv2, 100 to reach Lv3, 60 left toward Lv4 (needs 200).
            Assert.That(result.Level, Is.EqualTo(3));
            Assert.That(result.LevelsGained, Is.EqualTo(2));
            Assert.That(result.Experience, Is.EqualTo(60));
        }

        [Test]
        public void TeamExperience_StopsAtMaxLevel()
        {
            TeamExperienceCurve curve = new TeamExperienceCurve(10, 1f, 3);

            TeamExperienceResult result = TeamExperienceRules.Add(curve, 1, 0, 1000);

            Assert.That(result.Level, Is.EqualTo(3));
            Assert.That(result.Experience, Is.EqualTo(0));
            Assert.That(curve.ExpToNext(3), Is.EqualTo(0));
            Assert.That(TeamExperienceRules.Add(curve, 3, 0, 50).LevelsGained, Is.EqualTo(0));
        }

        [Test]
        public void OneTimeGrant_IsGrantedOnlyOnce()
        {
            OneTimeGrantRegistry grants = new OneTimeGrantRegistry();

            Assert.That(grants.TryGrant(42), Is.True);
            Assert.That(grants.TryGrant(42), Is.False);
            Assert.That(grants.WasGranted(42), Is.True);
        }

        [Test]
        public void Skill1_IsOwnedAtLevel1_AndNothingElseUnlocksBeforeLevel3()
        {
            byte[] levels = SkillProgressionRules.CreateInitialSkillLevels();

            Assert.That(levels, Is.EqualTo(new byte[] { 1, 0, 0, 0 }));
            for (int slot = 0; slot < 4; slot++)
                Assert.That(SkillProgressionRules.IsUnlockEligible(Schedule, levels, 2, slot), Is.False, $"slot {slot}");
        }

        [Test]
        public void AfterPickingSkill2AtLevel3_Skill3WaitsUntilLevel5()
        {
            byte[] levels = { 1, 1, 0, 0 };

            Assert.That(SkillProgressionRules.IsUnlockEligible(Schedule, levels, 4, 2), Is.False);
            Assert.That(SkillProgressionRules.IsUnlockEligible(Schedule, levels, 5, 2), Is.True);
        }

        [Test]
        public void Ultimate_UnlocksAtLevel8_AndASkippedUnlockStaysAvailable()
        {
            byte[] levels = { 1, 1, 1, 0 };
            Assert.That(SkillProgressionRules.IsUnlockEligible(Schedule, levels, 7, 3), Is.False);
            Assert.That(SkillProgressionRules.IsUnlockEligible(Schedule, levels, 8, 3), Is.True);

            // Points spent only on Skill 1 until Lv9: every missing skill can still be unlocked.
            byte[] skipped = { 1, 0, 0, 0 };
            for (int slot = 1; slot < 4; slot++)
                Assert.That(SkillProgressionRules.IsUnlockEligible(Schedule, skipped, 9, slot), Is.True, $"slot {slot}");
        }

        [Test]
        public void SkillLevel_IsCappedAt4()
        {
            byte[] levels = { 4, 3, 0, 0 };

            Assert.That(SkillProgressionRules.IsUpgradeEligible(Schedule, levels, 0), Is.False);
            Assert.That(SkillProgressionRules.IsUpgradeEligible(Schedule, levels, 1), Is.True);
        }

        [Test]
        public void CanLevelUp_NeedsAPoint_AndFollowsTheUnlockSchedule()
        {
            byte[] start = { 1, 0, 0, 0 };

            Assert.That(SkillProgressionRules.CanLevelUp(Schedule, start, 2, 0, 0), Is.False, "no point");
            Assert.That(SkillProgressionRules.CanLevelUp(Schedule, start, 2, 1, 0), Is.True, "upgrade skill 1");
            Assert.That(SkillProgressionRules.CanLevelUp(Schedule, start, 2, 1, 1), Is.False, "skill 2 before Lv3");
            Assert.That(SkillProgressionRules.CanLevelUp(Schedule, start, 3, 1, 1), Is.True);
            Assert.That(SkillProgressionRules.CanLevelUp(Schedule, new byte[] { 1, 1, 0, 0 }, 4, 1, 2), Is.False, "second pick waits for Lv5");
            Assert.That(SkillProgressionRules.CanLevelUp(Schedule, new byte[] { 1, 1, 1, 0 }, 7, 1, 3), Is.False);
            Assert.That(SkillProgressionRules.CanLevelUp(Schedule, new byte[] { 1, 1, 1, 0 }, 8, 1, 3), Is.True);
            Assert.That(SkillProgressionRules.CanLevelUp(Schedule, new byte[] { 4, 0, 0, 0 }, 20, 5, 0), Is.False, "cap Lv4");
            Assert.That(SkillProgressionRules.CanLevelUp(Schedule, start, 20, 5, 4), Is.False, "slot out of range");
        }

        [Test]
        public void RewardRoll_FollowsKindWeights()
        {
            List<RewardTableEntry> table = new List<RewardTableEntry>
            {
                new RewardTableEntry(RewardKind.Gold, 70, 1, 3),
                new RewardTableEntry(RewardKind.Fragment, 25, 1, 1, new float[] { 1, 1, 0, 0, 0, 0 }),
                new RewardTableEntry(RewardKind.RareFragment, 5, 1, 1, new float[] { 0, 0, 1, 1, 0, 0 })
            };
            System.Random random = new System.Random(1234);
            Dictionary<RewardKind, int> counts = new Dictionary<RewardKind, int>();
            const int rolls = 20000;
            for (int index = 0; index < rolls; index++)
            {
                RewardRoll roll = RewardRoller.Roll(table, random);
                counts[roll.Kind] = counts.TryGetValue(roll.Kind, out int count) ? count + 1 : 1;
                if (roll.Kind == RewardKind.Fragment)
                    Assert.That(new[] { RewardTier.Gray, RewardTier.Green }, Has.Member(roll.Tier));
                if (roll.Kind == RewardKind.RareFragment)
                    Assert.That(new[] { RewardTier.Blue, RewardTier.Purple }, Has.Member(roll.Tier));
                if (roll.Kind == RewardKind.Gold)
                    Assert.That(roll.Amount, Is.InRange(1, 3));
            }

            Assert.That(counts[RewardKind.Gold] / (double)rolls, Is.EqualTo(0.70).Within(0.02));
            Assert.That(counts[RewardKind.Fragment] / (double)rolls, Is.EqualTo(0.25).Within(0.02));
            Assert.That(counts[RewardKind.RareFragment] / (double)rolls, Is.EqualTo(0.05).Within(0.01));
        }

        [Test]
        public void RewardRoll_FromEmptyTable_IsEmpty()
        {
            Assert.That(RewardRoller.Roll(new List<RewardTableEntry>(), new System.Random(1)).IsEmpty, Is.True);
        }

        [Test]
        public void WavePlan_MatchesTheTwentyWaveDesign()
        {
            int[] miniBoss = Enumerable.Range(1, 20).Where(wave => WavePlanRules.GetExpectedKind(wave) == WaveKind.MiniBoss).ToArray();
            int[] boss = Enumerable.Range(1, 20).Where(wave => WavePlanRules.GetExpectedKind(wave) == WaveKind.Boss).ToArray();
            int[] elites = Enumerable.Range(1, 20).Where(WavePlanRules.RequiresElites).ToArray();

            Assert.That(miniBoss, Is.EqualTo(new[] { 5, 15 }));
            Assert.That(boss, Is.EqualTo(new[] { 10, 20 }));
            Assert.That(elites, Is.EqualTo(new[] { 16, 17, 18, 19 }));
            Assert.That(WavePlanRules.IsFinalWave(20), Is.True);
        }
    }
}
