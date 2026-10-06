using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Exposes only the room data a client needs before joining Fusion.
/// </summary>
public sealed class GetRoomResponse
{
    public required string RoomCode { get; init; }
    public required RoomStatus Status { get; init; }
    public string? PhotonRegion { get; init; }
    public int MaxPlayers { get; init; }
    public string? FailureReason { get; init; }
    public string? JoinTicket { get; init; }
}
