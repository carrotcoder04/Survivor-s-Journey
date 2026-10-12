namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Confirms that the server created its Fusion session successfully.
/// </summary>
public sealed class ServerFusionReadyRequest
{
    public string RoomCode { get; init; } = string.Empty;
    public string ServerId { get; init; } = string.Empty;
    public string ServerSessionId { get; init; } = string.Empty;
    public string PhotonRegion { get; init; } = string.Empty;
}
