namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Represents a client's request to allocate a new dedicated room.
/// </summary>
public sealed class CreateRoomRequest
{
    public string PreferredRegion { get; init; } = string.Empty;
}
