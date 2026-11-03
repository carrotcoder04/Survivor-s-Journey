using Gameplay.Progression;
using UnityEngine;

namespace Gameplay.UI
{
    /// <summary>Vietnamese names and colours of run rewards, shared by the reward popups and the result screen.</summary>
    public static class RewardText
    {
        public static string KindName(RewardKind kind)
        {
            switch (kind)
            {
                case RewardKind.Gold: return "vàng";
                case RewardKind.Fragment: return "Mảnh";
                case RewardKind.RareFragment: return "Mảnh hiếm";
                case RewardKind.Equipment: return "Trang bị";
                default: return "Đồ boss";
            }
        }

        public static string TierName(RewardTier tier)
        {
            switch (tier)
            {
                case RewardTier.Gray: return "Xám";
                case RewardTier.Green: return "Xanh lá";
                case RewardTier.Blue: return "Xanh dương";
                case RewardTier.Purple: return "Tím";
                case RewardTier.Gold: return "Vàng";
                default: return "Đỏ";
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
                ? $"+{amount} vàng"
                : $"+{amount} {KindName(kind)} {TierName(tier)}";
        }

        public static Color ColorOf(RewardKind kind, RewardTier tier)
        {
            return kind == RewardKind.Gold ? new Color(1f, 0.85f, 0.25f) : TierColor(tier);
        }
    }
}
