using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Domain.Rooms;

/// <summary>
/// Defines the legal state transitions for a dedicated-server room.
/// </summary>
public interface IRoomLifecycle
{
    bool CanTransition(RoomStatus currentStatus, RoomStatus nextStatus);
}
