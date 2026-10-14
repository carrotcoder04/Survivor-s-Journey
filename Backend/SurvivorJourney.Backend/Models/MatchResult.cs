namespace SurvivorJourney.Backend.Models;

/// <summary>
/// The dedicated server's final, authoritative outcome for one match.
/// The backend only validates and records it; it never computes damage, XP or loot.
/// </summary>
public sealed class MatchResult
{
    public required string Outcome { get; init; }
    public int WavesCleared { get; init; }
    public int TeamLevel { get; init; }
    public DateTimeOffset ReportedAt { get; init; }
    public List<PlayerMatchReward> Rewards { get; init; } = [];

    public MatchResult Clone()
    {
        return new MatchResult
        {
            Outcome = Outcome,
            WavesCleared = WavesCleared,
            TeamLevel = TeamLevel,
            ReportedAt = ReportedAt,
            Rewards = Rewards.Select(reward => reward.Clone()).ToList()
        };
    }
}

public sealed class PlayerMatchReward
{
    public required string UserId { get; init; }
    public int Gold { get; init; }
    public List<RewardItem> Items { get; init; } = [];

    public PlayerMatchReward Clone()
    {
        return new PlayerMatchReward
        {
            UserId = UserId,
            Gold = Gold,
            Items = Items.Select(item => item with { }).ToList()
        };
    }
}

public sealed record RewardItem(string Kind, string Tier, int Amount);
