namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Is sent by an allocated server immediately before it starts Fusion.
/// </summary>
public sealed class ServerFusionStartingRequest
{
    public string RoomCode { get; init; } = string.Empty;
    public string PlayFabSessionId { get; init; } = string.Empty;
}
