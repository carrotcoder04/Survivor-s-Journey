using System;

namespace Network.Photon
{
    /// <summary>
    /// Final result built by authoritative gameplay (MatchDirector). Not sent to the backend yet:
    /// match results and rewards are a later step.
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
        public string userId;
        public int gold;
        public MatchEndRewardItem[] items = Array.Empty<MatchEndRewardItem>();
    }

    [Serializable]
    public sealed class MatchEndRewardItem
    {
        public string kind;
        public string tier;
        public int amount;
    }
}
