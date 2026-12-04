using Gameplay.Progression;
using UnityEngine;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>Localized names and colours of run rewards, shared by the reward popups and the result screen.</summary>
    public static class RewardText
    {
        public static string KindName(RewardKind kind)
        {
            switch (kind)
            {
                case RewardKind.Gold: return Loc.Get("currency.gold");
                case RewardKind.Fragment: return Loc.Get("reward.fragment");
                case RewardKind.RareFragment: return Loc.Get("reward.rare_fragment");
                case RewardKind.Equipment: return Loc.Get("reward.equipment");
                default: return Loc.Get("reward.boss_item");
            }
        }

        public static string TierName(RewardTier tier)
        {
            switch (tier)
            {
                case RewardTier.Gray: return Loc.Get("tier.gray");
                case RewardTier.Green: return Loc.Get("tier.green");
                case RewardTier.Blue: return Loc.Get("tier.blue");
                case RewardTier.Purple: return Loc.Get("tier.purple");
                case RewardTier.Gold: return Loc.Get("tier.gold");
                default: return Loc.Get("tier.red");
            }
        }

        public static Color TierColor(RewardTier tier)
        {
            switch (tier)
            {
                case RewardTier.Gray: return new Color(0.8f, 0.8f, 0.8f);
                case RewardTier.Green: return new Color(0.4f, 1f, 0.4f);
                case RewardTier.Blue: return new Color(0.4f, 0.7f, 1f);
                case RewardTier.Purple: return new Color(0.8f, 0.45f, 1f);
                case RewardTier.Gold: return new Color(1f, 0.85f, 0.25f);
                default: return new Color(1f, 0.35f, 0.3f);
            }
        }

        /// <summary>"+15 vàng" or "+1 Mảnh hiếm Tím".</summary>
        public static string Describe(RewardKind kind, RewardTier tier, int amount)
        {
            return kind == RewardKind.Gold
                ? Loc.Get("reward.gold_amount", amount)
                : Loc.Get("reward.item_amount", amount, KindName(kind), TierName(tier));
        }

        public static Color ColorOf(RewardKind kind, RewardTier tier)
        {
            return kind == RewardKind.Gold ? new Color(1f, 0.85f, 0.25f) : TierColor(tier);
        }
    }
}
