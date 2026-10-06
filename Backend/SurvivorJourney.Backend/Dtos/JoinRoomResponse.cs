namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Contains the server-selected Fusion connection information for one admitted player.
/// </summary>
public sealed class JoinRoomResponse
{
    public required string RoomCode { get; init; }
    public required string PhotonRegion { get; init; }
    public required string JoinTicket { get; init; }
}
