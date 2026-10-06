using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Returns the public room identity after allocation has been requested.
/// </summary>
public sealed class CreateRoomResponse
{
    public required string RoomCode { get; init; }
    public required RoomStatus Status { get; init; }
    public required string PhotonRegion { get; init; }
    public int MaxPlayers { get; init; }
}
