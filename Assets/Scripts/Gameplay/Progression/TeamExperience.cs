using System;

namespace Gameplay.Progression
{
    /// <summary>
    /// Shared-team experience curve. Pure logic: the dedicated server owns the only mutable
    /// instance of the values and publishes them through networked state.
    /// </summary>
    [Serializable]
    public struct TeamExperienceCurve
    {
        public int baseExpToLevel2;
        public float growthPerLevel;
        public int maxLevel;

        public TeamExperienceCurve(int baseExpToLevel2, float growthPerLevel, int maxLevel)
        {
            this.baseExpToLevel2 = baseExpToLevel2;
            this.growthPerLevel = growthPerLevel;
            this.maxLevel = maxLevel;
        }

        public int MaxLevel => Math.Max(1, maxLevel);

        /// <summary>Experience needed to go from <paramref name="level"/> to level + 1 (0 at max level).</summary>
        public int ExpToNext(int level)
        {
            if (level >= MaxLevel)
                return 0;

            double growth = Math.Max(1d, growthPerLevel);
            double value = Math.Max(1, baseExpToLevel2) * Math.Pow(growth, Math.Max(0, level - 1));
            return (int)Math.Min(int.MaxValue / 2, Math.Round(value));
        }
    }

    public readonly struct TeamExperienceResult
    {
        public TeamExperienceResult(int level, int experience, int levelsGained)
        {
            Level = level;
            Experience = experience;
            LevelsGained = levelsGained;
        }

        public int Level { get; }
        public int Experience { get; }
        public int LevelsGained { get; }
    }

    public static class TeamExperienceRules
    {
        /// <summary>
        /// Adds experience and carries overflow into following levels. At max level experience stops at 0
        /// so the HUD shows a full bar instead of a growing number.
        /// </summary>
        public static TeamExperienceResult Add(TeamExperienceCurve curve, int level, int experience, int amount)
        {
            level = Math.Max(1, Math.Min(level, curve.MaxLevel));
            experience = Math.Max(0, experience);
            if (amount <= 0 || level >= curve.MaxLevel)
                return new TeamExperienceResult(level, level >= curve.MaxLevel ? 0 : experience, 0);

            long total = (long)experience + amount;
            int gained = 0;
            while (level < curve.MaxLevel)
            {
                int needed = curve.ExpToNext(level);
                if (total < needed)
                    break;

                total -= needed;
                level++;
                gained++;
            }

            if (level >= curve.MaxLevel)
                total = 0;

            return new TeamExperienceResult(level, (int)total, gained);
        }
    }
}
