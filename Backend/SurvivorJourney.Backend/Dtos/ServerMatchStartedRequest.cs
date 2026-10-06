namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Marks a room as in-game after the dedicated authority accepts a start request.
/// </summary>
public sealed class ServerMatchStartedRequest
{
    public string RoomCode { get; init; } = string.Empty;
    public string PlayFabSessionId { get; init; } = string.Empty;
}
