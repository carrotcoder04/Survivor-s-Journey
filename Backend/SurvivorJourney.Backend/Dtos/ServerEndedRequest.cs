namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Marks a room as ended when its dedicated server finishes normally.
/// </summary>
public sealed class ServerEndedRequest
{
    public string RoomCode { get; init; } = string.Empty;
    public string ServerId { get; init; } = string.Empty;
    public string ServerSessionId { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
}
