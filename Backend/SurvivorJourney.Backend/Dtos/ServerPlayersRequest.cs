namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Full snapshot of the users currently admitted to the dedicated server's lobby or match.
/// Sent on every join/leave so the backend can enforce room capacity before issuing tickets.
/// </summary>
public sealed class ServerPlayersRequest
{
    public string RoomCode { get; init; } = string.Empty;
    public string ServerId { get; init; } = string.Empty;
    public string ServerSessionId { get; init; } = string.Empty;
    public List<string> UserIds { get; init; } = [];
}
