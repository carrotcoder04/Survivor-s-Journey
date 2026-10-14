namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Launch data consumed only by the allocated server. Secrets in it are scoped to this one
/// room/session (callback credential and room-derived join-ticket keys); no global secret is included.
/// </summary>
public sealed class GameServerSessionMetadata
{
    public required string RoomCode { get; init; }
    public required string PhotonRegion { get; init; }
    public required string ServerId { get; init; }
    public required string ServerSessionId { get; init; }
    public required string BackendBaseUrl { get; init; }
    public required string ServerCallbackCredential { get; init; }
    public required IReadOnlyList<JoinTicketSigningKey> JoinTicketSigningKeys { get; init; }
    public int MaxPlayers { get; init; }
    public int EmptyRoomTimeoutSeconds { get; init; }
    public int JoinTicketLifetimeSeconds { get; init; }
}
