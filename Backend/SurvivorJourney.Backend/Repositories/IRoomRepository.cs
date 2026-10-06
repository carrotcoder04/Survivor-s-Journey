using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Repositories;

/// <summary>
/// Defines persistence operations for room orchestration state.
/// </summary>
public interface IRoomRepository
{
    Task<bool> TryAddAsync(Room room, CancellationToken cancellationToken);
    Task<Room?> GetAsync(string roomCode, CancellationToken cancellationToken);
    Task<Room?> UpdateAsync(string roomCode, Action<Room> update, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<Room>> GetAllAsync(CancellationToken cancellationToken);
    Task RemoveAsync(string roomCode, CancellationToken cancellationToken);
}
