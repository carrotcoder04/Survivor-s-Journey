namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Reports a non-recoverable server bootstrap or Fusion startup failure.
/// </summary>
public sealed class ServerFailedRequest
{
    public string RoomCode { get; init; } = string.Empty;
    public string PlayFabSessionId { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}
