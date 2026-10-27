using System;
using System.Collections.Generic;

namespace Gameplay.Progression
{
    /// <summary>
    /// Fixed four-skill progression for one hero during one run.
    /// Slot 0 = Skill 1 (owned from Lv1), slots 1/2 = Skill 2/3 (first at Lv3, the other at Lv5),
    /// slot 3 = Ultimate (Lv8). Every owned skill can be raised to MaxSkillLevel.
    /// Each team level grants one skill point; spending it unlocks or raises one skill.
    /// </summary>
    [Serializable]
    public struct SkillUnlockSchedule
    {
        public int firstChoiceSkillLevel;
        public int secondChoiceSkillLevel;
        public int ultimateLevel;
        public int maxSkillLevel;

        public static SkillUnlockSchedule Default => new SkillUnlockSchedule
        {
            firstChoiceSkillLevel = 3,
            secondChoiceSkillLevel = 5,
            ultimateLevel = 8,
            maxSkillLevel = 4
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

        /// <summary>Spending one skill point on <paramref name="slot"/> either unlocks it or raises its level.</summary>
        public static bool CanLevelUp(SkillUnlockSchedule schedule, IReadOnlyList<byte> skillLevels, int teamLevel, int availablePoints, int slot)
        {
            return availablePoints > 0
                && (IsUnlockEligible(schedule, skillLevels, teamLevel, slot) || IsUpgradeEligible(schedule, skillLevels, slot));
        }
    }
}
