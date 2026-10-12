namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Describes the server process authorized to operate a single room.
/// </summary>
public sealed class ServerTicketClaims
{
    public required string ServerId { get; init; }
    public required string RoomCode { get; init; }
    public required string ServerSessionId { get; init; }
    public required long IssuedAtUnixSeconds { get; init; }
    public required long ExpiresAtUnixSeconds { get; init; }
}
