using System;
using System.Collections.Generic;

namespace Gameplay.Progression
{
    public enum RewardKind : byte
    {
        Gold = 0,
        Fragment = 1,
        RareFragment = 2,
        Equipment = 3,
        BossEquipment = 4
    }

    /// <summary>Fragment / item quality: Xám, Xanh lá, Xanh dương, Tím, Vàng, Đỏ.</summary>
    public enum RewardTier : byte
    {
        Gray = 0,
        Green = 1,
        Blue = 2,
        Purple = 3,
        Gold = 4,
        Red = 5
    }

    /// <summary>
    /// One weighted line of a reward table. Tier weights are indexed by RewardTier and are pure
    /// balancing data: an all-zero array means the line always yields Gray.
    /// </summary>
    [Serializable]
    public sealed class RewardTableEntry
    {
        public RewardKind kind;
        public float weight = 1f;
        public int minAmount = 1;
        public int maxAmount = 1;
        public float[] tierWeights = new float[6];

        public RewardTableEntry()
        {
        }

        public RewardTableEntry(RewardKind kind, float weight, int minAmount, int maxAmount, float[] tierWeights = null)
        {
            this.kind = kind;
            this.weight = weight;
            this.minAmount = minAmount;
            this.maxAmount = maxAmount;
            this.tierWeights = tierWeights ?? new float[6];
        }
    }

    public readonly struct RewardRoll
    {
        public RewardRoll(RewardKind kind, RewardTier tier, int amount)
        {
            Kind = kind;
            Tier = tier;
            Amount = amount;
        }

        public RewardKind Kind { get; }
        public RewardTier Tier { get; }
        public int Amount { get; }
        public bool IsEmpty => Amount <= 0;
    }

    public static class RewardRoller
    {
        public const int TierCount = 6;

        /// <summary>
        /// Server-side roll. Returns an empty roll when the table has no positive weight.
        /// </summary>
        public static RewardRoll Roll(IReadOnlyList<RewardTableEntry> entries, Random random)
        {
            if (random == null)
                throw new ArgumentNullException(nameof(random));

            RewardTableEntry entry = PickEntry(entries, random);
            if (entry == null)
                return default;

            int min = Math.Max(0, Math.Min(entry.minAmount, entry.maxAmount));
            int max = Math.Max(min, Math.Max(entry.minAmount, entry.maxAmount));
            int amount = random.Next(min, max + 1);
            RewardTier tier = entry.kind == RewardKind.Gold ? RewardTier.Gray : PickTier(entry.tierWeights, random);
            return new RewardRoll(entry.kind, tier, amount);
        }

        private static RewardTableEntry PickEntry(IReadOnlyList<RewardTableEntry> entries, Random random)
        {
            if (entries == null)
                return null;

            double total = 0d;
            foreach (RewardTableEntry entry in entries)
            {
                if (entry != null && entry.weight > 0f)
                    total += entry.weight;
            }

            if (total <= 0d)
                return null;

            double roll = random.NextDouble() * total;
            RewardTableEntry last = null;
            foreach (RewardTableEntry entry in entries)
            {
                if (entry == null || entry.weight <= 0f)
                    continue;

                last = entry;
                roll -= entry.weight;
                if (roll < 0d)
                    return entry;
            }

            return last;
        }

        private static RewardTier PickTier(float[] weights, Random random)
        {
            if (weights == null)
                return RewardTier.Gray;

            double total = 0d;
            for (int index = 0; index < Math.Min(weights.Length, TierCount); index++)
                total += Math.Max(0f, weights[index]);

            if (total <= 0d)
                return RewardTier.Gray;

            double roll = random.NextDouble() * total;
            for (int index = 0; index < Math.Min(weights.Length, TierCount); index++)
            {
                roll -= Math.Max(0f, weights[index]);
                if (roll < 0d)
                    return (RewardTier)index;
            }

            return RewardTier.Gray;
        }
    }

    /// <summary>
    /// Guards one-time grants (enemy EXP, drops, chests, wave bonuses). The server keys every grant
    /// by a stable id; a second grant for the same id is ignored.
    /// </summary>
    public sealed class OneTimeGrantRegistry
    {
        private readonly HashSet<long> _granted = new HashSet<long>();

        public bool TryGrant(long grantId)
        {
            return _granted.Add(grantId);
        }

        public bool WasGranted(long grantId)
        {
            return _granted.Contains(grantId);
        }

        public void Clear()
        {
            _granted.Clear();
        }
    }
}
