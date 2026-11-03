using System;
using Gameplay.Progression;
using UnityEngine;

namespace Gameplay.Data
{
    /// <summary>One run reward (kind + tier) and the real item it stands for outside the match.</summary>
    [Serializable]
    public sealed class RunRewardItem
    {
        public RewardKind kind;
        public RewardTier tier;
        [Tooltip("ItemDefinition id (Tools/Game Data/Item Editor).")]
        public int itemId;
    }

    /// <summary>
    /// Which item every run reward becomes, so the result screen shows the same icon, name and rarity as the bag and
    /// the end-of-match report can name real items. Gold is a currency and is not listed here. Referenced by MatchConfig.
    /// </summary>
    [CreateAssetMenu(fileName = "RunRewardItemMap", menuName = "Gameplay/Run Reward Item Map")]
    public sealed class RunRewardItemMap : ScriptableObject
    {
        [SerializeField] private RunRewardItem[] items = Array.Empty<RunRewardItem>();

        /// <summary>Item id for this reward, the same kind at any tier as a fallback, or 0 when unmapped.</summary>
        public int GetItemId(RewardKind kind, RewardTier tier)
        {
            int fallback = 0;
            foreach (RunRewardItem entry in items)
            {
                if (entry == null || entry.kind != kind)
                    continue;
                if (entry.tier == tier)
                    return entry.itemId;
                if (fallback == 0)
                    fallback = entry.itemId;
            }

            return fallback;
        }
    }
}
