namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Confirms that the server created its Fusion session successfully.
/// </summary>
public sealed class ServerFusionReadyRequest
{
    public string RoomCode { get; init; } = string.Empty;
    public string PlayFabSessionId { get; init; } = string.Empty;
    public string PhotonRegion { get; init; } = string.Empty;
}
