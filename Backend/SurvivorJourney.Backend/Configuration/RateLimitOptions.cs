namespace SurvivorJourney.Backend.Configuration;

/// <summary>
/// Per-player request quotas. Partitioning is by the X-Player-Id header, falling back to
/// the remote IP, so one caller cannot exhaust the quota of every other player.
/// </summary>
public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimits";

    public int RoomCreatePerPlayerPerMinute { get; init; } = 5;
    public int RoomJoinPerPlayerPerMinute { get; init; } = 20;
    public int RoomStatusPerPlayerPerMinute { get; init; } = 120;
}
