namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Represents the backend-visible lifecycle of one dedicated game room.
/// </summary>
public enum RoomStatus
{
    Allocating,
    ServerStarting,
    FusionStarting,
    Ready,
    InGame,
    Ended,
    Failed
}
