namespace SurvivorJourney.Backend.Infrastructure.Persistence;

/// <summary>
/// Stores the durable control-plane allocation state for a room server.
/// </summary>
public sealed class ServerAllocationRecord
{
    public Guid Id { get; set; }
    public Guid RoomId { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string ProviderSessionId { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public RoomRecord Room { get; set; } = null!;
}
