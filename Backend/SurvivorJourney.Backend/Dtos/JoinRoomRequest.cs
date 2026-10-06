namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Carries optional presentation data for an authenticated player's room admission request.
/// </summary>
public sealed class JoinRoomRequest
{
    public string DisplayName { get; init; } = string.Empty;
}
