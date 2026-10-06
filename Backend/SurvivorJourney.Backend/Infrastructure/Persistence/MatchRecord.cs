namespace SurvivorJourney.Backend.Infrastructure.Persistence;

/// <summary>
/// Stores a match summary after the authoritative server reports lifecycle events.
/// </summary>
public sealed class MatchRecord
{
    public Guid Id { get; set; }
    public Guid RoomId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? Result { get; set; }
    public string? ServerId { get; set; }
    public RoomRecord Room { get; set; } = null!;
}
