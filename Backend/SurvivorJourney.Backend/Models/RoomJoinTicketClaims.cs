namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Signed, short-lived admission data consumed by the dedicated server.
/// </summary>
public sealed class RoomJoinTicketClaims
{
    public int Version { get; init; }
    public required string KeyId { get; init; }
    public required string RoomCode { get; init; }
    public required string PlayFabSessionId { get; init; }
    public required string UserId { get; init; }
    public required string DisplayName { get; init; }
    public required string Nonce { get; init; }
    public long IssuedAtUnixSeconds { get; init; }
    public long ExpiresAtUnixSeconds { get; init; }
}
