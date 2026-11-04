using System;

namespace Network.Photon
{
    /// <summary>
    /// Final result built by authoritative gameplay (MatchDirector). DedicatedServerBootstrap sends it to the backend
    /// (MessageTag.MatchResult), which grants the gold and mapped items to the real characters.
    /// </summary>
    [Serializable]
    public sealed class MatchEndReport
    {
        public string outcome;
        public int wavesCleared;
        public int teamLevel;
        public MatchEndPlayerReward[] rewards = Array.Empty<MatchEndPlayerReward>();
    }

    [Serializable]
    public sealed class MatchEndPlayerReward
    {
        /// <summary>Admitted id of the player (the backend CharacterId as text).</summary>
        public string userId;
        public int gold;
        public MatchEndRewardItem[] items = Array.Empty<MatchEndRewardItem>();
        /// <summary>Potions drunk in the match (itemId + amount), taken off the bag by the backend.</summary>
        public MatchEndRewardItem[] consumed = Array.Empty<MatchEndRewardItem>();
    }

    [Serializable]
    public sealed class MatchEndRewardItem
    {
        public string kind;
        public string tier;
        public int amount;
        /// <summary>The real item this reward becomes (RunRewardItemMap); 0 when unmapped.</summary>
        public int itemId;
    }
}
