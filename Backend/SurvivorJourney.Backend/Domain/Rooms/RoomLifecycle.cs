using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Domain.Rooms;

/// <summary>
/// Enforces the backend room lifecycle independently of HTTP delivery order.
/// </summary>
public sealed class RoomLifecycle : IRoomLifecycle
{
    public bool CanTransition(RoomStatus currentStatus, RoomStatus nextStatus)
    {
        return nextStatus switch
        {
            RoomStatus.ServerStarting => currentStatus == RoomStatus.Allocating,
            RoomStatus.FusionStarting => currentStatus is RoomStatus.Allocating or RoomStatus.ServerStarting,
            RoomStatus.Ready => currentStatus is RoomStatus.Allocating or RoomStatus.ServerStarting or RoomStatus.FusionStarting,
            RoomStatus.InGame => currentStatus == RoomStatus.Ready,
            RoomStatus.Ended => currentStatus is RoomStatus.Allocating
                or RoomStatus.ServerStarting
                or RoomStatus.FusionStarting
                or RoomStatus.Ready
                or RoomStatus.InGame,
            RoomStatus.Failed => currentStatus is RoomStatus.Allocating
                or RoomStatus.ServerStarting
                or RoomStatus.FusionStarting
                or RoomStatus.Ready
                or RoomStatus.InGame,
            _ => false
        };
    }
}
