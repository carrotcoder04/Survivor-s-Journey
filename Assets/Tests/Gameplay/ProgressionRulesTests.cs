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
        public void Level3_AlwaysOffersBothSkill2AndSkill3_RegardlessOfRandomSeed()
        {
            byte[] levels = { 1, 0, 0, 0 };
            for (int seed = 0; seed < 200; seed++)
            {
                List<LevelUpOption> offers = SkillProgressionRules.BuildOffers(Schedule, levels, 3, 6, new System.Random(seed));

                Assert.That(offers.Count, Is.EqualTo(3));
                Assert.That(offers, Has.Member(new LevelUpOption(LevelUpOptionKind.UnlockSkill, 1)));
                Assert.That(offers, Has.Member(new LevelUpOption(LevelUpOptionKind.UnlockSkill, 2)));
                Assert.That(offers[0].Kind, Is.EqualTo(LevelUpOptionKind.UnlockSkill), "Timeout fallback picks a mandatory unlock.");
            }
        }

        [Test]
        public void AfterPickingSkill2AtLevel3_Skill3WaitsUntilLevel5()
        {
            byte[] levels = { 1, 1, 0, 0 };

            Assert.That(SkillProgressionRules.IsUnlockEligible(Schedule, levels, 4, 2), Is.False);
            Assert.That(SkillProgressionRules.IsUnlockEligible(Schedule, levels, 5, 2), Is.True);
            List<LevelUpOption> offers = SkillProgressionRules.BuildOffers(Schedule, levels, 5, 6, new System.Random(1));
            Assert.That(offers, Has.Member(new LevelUpOption(LevelUpOptionKind.UnlockSkill, 2)));
        }

        [Test]
        public void Ultimate_UnlocksAtLevel8_AndASkippedUnlockStaysOffered()
        {
            byte[] levels = { 1, 1, 1, 0 };
            Assert.That(SkillProgressionRules.IsUnlockEligible(Schedule, levels, 7, 3), Is.False);
            Assert.That(SkillProgressionRules.IsUnlockEligible(Schedule, levels, 8, 3), Is.True);

            // The player picked stats at Lv3 and Lv5: every later offer still contains the missing skills.
            byte[] skipped = { 1, 0, 0, 0 };
            List<LevelUpOption> offers = SkillProgressionRules.BuildOffers(Schedule, skipped, 9, 6, new System.Random(7));
            Assert.That(offers.Where(option => option.Kind == LevelUpOptionKind.UnlockSkill).Select(option => option.Index),
                Is.EquivalentTo(new[] { 1, 2, 3 }));
        }

        [Test]
        public void SkillLevel_IsCappedAt4()
        {
            byte[] levels = { 4, 3, 0, 0 };

            Assert.That(SkillProgressionRules.IsUpgradeEligible(Schedule, levels, 0), Is.False);
            Assert.That(SkillProgressionRules.IsUpgradeEligible(Schedule, levels, 1), Is.True);
            Assert.That(SkillProgressionRules.CanApply(Schedule, levels, 10, 6, new LevelUpOption(LevelUpOptionKind.UpgradeSkill, 0)), Is.False);
            for (int seed = 0; seed < 100; seed++)
            {
                List<LevelUpOption> offers = SkillProgressionRules.BuildOffers(Schedule, levels, 4, 6, new System.Random(seed));
                Assert.That(offers, Has.No.Member(new LevelUpOption(LevelUpOptionKind.UpgradeSkill, 0)));
            }
        }

        [Test]
        public void CanApply_RejectsUnlocksTheServerDidNotEntitle()
        {
            byte[] levels = { 1, 0, 0, 0 };

            Assert.That(SkillProgressionRules.CanApply(Schedule, levels, 2, 6, new LevelUpOption(LevelUpOptionKind.UnlockSkill, 1)), Is.False);
            Assert.That(SkillProgressionRules.CanApply(Schedule, levels, 3, 6, new LevelUpOption(LevelUpOptionKind.UnlockSkill, 3)), Is.False);
            Assert.That(SkillProgressionRules.CanApply(Schedule, levels, 3, 6, new LevelUpOption(LevelUpOptionKind.StatBoost, 6)), Is.False);
            Assert.That(SkillProgressionRules.CanApply(Schedule, levels, 3, 6, new LevelUpOption(LevelUpOptionKind.UnlockSkill, 1)), Is.True);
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
