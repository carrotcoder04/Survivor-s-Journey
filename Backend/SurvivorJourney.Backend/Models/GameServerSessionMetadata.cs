namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Is serialized into local launch arguments and consumed only by the allocated server.
/// </summary>
public sealed class GameServerSessionMetadata
{
    public required string RoomCode { get; init; }
    public required string PhotonRegion { get; init; }
    public required string ServerId { get; init; }
    public required string ServerSessionId { get; init; }
    public required string BackendBaseUrl { get; init; }
    public required string ServerTicket { get; init; }
    public required string ServerTicketSecret { get; init; }
    public required IReadOnlyList<JoinTicketSigningKey> JoinTicketSigningKeys { get; init; }
    public int MaxPlayers { get; init; }
    public int EmptyRoomTimeoutSeconds { get; init; }
    public int JoinTicketLifetimeSeconds { get; init; }
}
