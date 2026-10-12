namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Reports a non-recoverable server bootstrap or Fusion startup failure.
/// </summary>
public sealed class ServerFailedRequest
{
    public string RoomCode { get; init; } = string.Empty;
    public string ServerId { get; init; } = string.Empty;
    public string ServerSessionId { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}
