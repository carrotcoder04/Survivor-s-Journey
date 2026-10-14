using System;
using System.Collections.Generic;

namespace Gameplay.Progression
{
    public enum LevelUpOptionKind : byte
    {
        None = 0,
        UnlockSkill = 1,
        UpgradeSkill = 2,
        StatBoost = 3
    }

    /// <summary>
    /// One choice shown on level-up. Index is a skill slot (0..3) or a stat-boost index.
    /// </summary>
    public readonly struct LevelUpOption : IEquatable<LevelUpOption>
    {
        public LevelUpOption(LevelUpOptionKind kind, int index)
        {
            Kind = kind;
            Index = index;
        }

        public LevelUpOptionKind Kind { get; }
        public int Index { get; }
        public bool IsValid => Kind != LevelUpOptionKind.None;

        public bool Equals(LevelUpOption other) => Kind == other.Kind && Index == other.Index;
        public override bool Equals(object obj) => obj is LevelUpOption other && Equals(other);
        public override int GetHashCode() => ((int)Kind * 397) ^ Index;
        public override string ToString() => $"{Kind}:{Index}";
    }

    /// <summary>
    /// Fixed four-skill progression for one hero during one run.
    /// Slot 0 = Skill 1 (owned from Lv1), slots 1/2 = Skill 2/3 (first at Lv3, the other at Lv5),
    /// slot 3 = Ultimate (Lv8). Every owned skill can be raised to MaxSkillLevel.
    /// </summary>
    [Serializable]
    public struct SkillUnlockSchedule
    {
        public int firstChoiceSkillLevel;
        public int secondChoiceSkillLevel;
        public int ultimateLevel;
        public int maxSkillLevel;
        public int optionsPerLevelUp;

        public static SkillUnlockSchedule Default => new SkillUnlockSchedule
        {
            firstChoiceSkillLevel = 3,
            secondChoiceSkillLevel = 5,
            ultimateLevel = 8,
            maxSkillLevel = 4,
            optionsPerLevelUp = 3
        };
    }

    public static class SkillProgressionRules
    {
        public const int SkillSlotCount = 4;
        public const int UltimateSlot = 3;

        public static byte[] CreateInitialSkillLevels()
        {
            return new byte[] { 1, 0, 0, 0 };
        }

        public static bool IsUnlockEligible(SkillUnlockSchedule schedule, IReadOnlyList<byte> skillLevels, int teamLevel, int slot)
        {
            if (skillLevels == null || slot < 0 || slot >= SkillSlotCount || skillLevels[slot] > 0)
                return false;

            switch (slot)
            {
                case 0:
                    return true;
                case 1:
                case 2:
                    int allowed = (teamLevel >= schedule.firstChoiceSkillLevel ? 1 : 0)
                        + (teamLevel >= schedule.secondChoiceSkillLevel ? 1 : 0);
                    int owned = (skillLevels[1] > 0 ? 1 : 0) + (skillLevels[2] > 0 ? 1 : 0);
                    return owned < allowed;
                default:
                    return teamLevel >= schedule.ultimateLevel;
            }
        }

        public static bool IsUpgradeEligible(SkillUnlockSchedule schedule, IReadOnlyList<byte> skillLevels, int slot)
        {
            return skillLevels != null
                && slot >= 0
                && slot < SkillSlotCount
                && skillLevels[slot] > 0
                && skillLevels[slot] < Math.Max(1, schedule.maxSkillLevel);
        }

        /// <summary>
        /// Builds the options for one level-up. Every skill the player is entitled to unlock is always
        /// included (so randomness can never lock a player out of the kit, even if they skipped an unlock
        /// earlier); remaining slots are filled randomly from skill upgrades and stat boosts.
        /// </summary>
        public static List<LevelUpOption> BuildOffers(
            SkillUnlockSchedule schedule,
            IReadOnlyList<byte> skillLevels,
            int teamLevel,
            int statBoostCount,
            Random random)
        {
            if (random == null)
                throw new ArgumentNullException(nameof(random));

            int optionCount = Math.Max(1, schedule.optionsPerLevelUp);
            List<LevelUpOption> offers = new List<LevelUpOption>(optionCount);
            for (int slot = 0; slot < SkillSlotCount; slot++)
            {
                if (IsUnlockEligible(schedule, skillLevels, teamLevel, slot))
                    offers.Add(new LevelUpOption(LevelUpOptionKind.UnlockSkill, slot));
            }

            List<LevelUpOption> pool = new List<LevelUpOption>();
            for (int slot = 0; slot < SkillSlotCount; slot++)
            {
                if (IsUpgradeEligible(schedule, skillLevels, slot))
                    pool.Add(new LevelUpOption(LevelUpOptionKind.UpgradeSkill, slot));
            }

            for (int boost = 0; boost < statBoostCount; boost++)
                pool.Add(new LevelUpOption(LevelUpOptionKind.StatBoost, boost));

            while (offers.Count < optionCount && pool.Count > 0)
            {
                int pick = random.Next(pool.Count);
                offers.Add(pool[pick]);
                pool.RemoveAt(pick);
            }

            return offers;
        }

        /// <summary>
        /// Re-validates an option against the current state (the server never trusts the client's view).
        /// </summary>
        public static bool CanApply(
            SkillUnlockSchedule schedule,
            IReadOnlyList<byte> skillLevels,
            int teamLevel,
            int statBoostCount,
            LevelUpOption option)
        {
            switch (option.Kind)
            {
                case LevelUpOptionKind.UnlockSkill:
                    return IsUnlockEligible(schedule, skillLevels, teamLevel, option.Index);
                case LevelUpOptionKind.UpgradeSkill:
                    return IsUpgradeEligible(schedule, skillLevels, option.Index);
                case LevelUpOptionKind.StatBoost:
                    return option.Index >= 0 && option.Index < statBoostCount;
                default:
                    return false;
            }
        }
    }
}
