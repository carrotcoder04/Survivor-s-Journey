namespace SurvivorJourney.Backend.Infrastructure.Persistence;

/// <summary>
/// Stores one player's durable membership history for a room.
/// </summary>
public sealed class RoomPlayerRecord
{
    public Guid Id { get; set; }
    public Guid RoomId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public DateTimeOffset JoinedAt { get; set; }
    public DateTimeOffset? LeftAt { get; set; }
    public RoomRecord Room { get; set; } = null!;
}
