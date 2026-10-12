namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Marks a room as in-game after the dedicated authority accepts a start request.
/// </summary>
public sealed class ServerMatchStartedRequest
{
    public string RoomCode { get; init; } = string.Empty;
    public string ServerId { get; init; } = string.Empty;
    public string ServerSessionId { get; init; } = string.Empty;
}
