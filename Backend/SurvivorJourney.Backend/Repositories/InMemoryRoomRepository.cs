using System.Collections.Concurrent;
using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Repositories;

/// <summary>
/// Holds transient room state for a single backend process.
/// </summary>
public sealed class InMemoryRoomRepository : IRoomRepository
{
    private readonly ConcurrentDictionary<string, Room> _rooms = new(StringComparer.Ordinal);
    private readonly object _updateGate = new();
    private readonly TimeProvider _timeProvider;

    public InMemoryRoomRepository()
        : this(TimeProvider.System)
    {
    }

    public InMemoryRoomRepository(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public Task<bool> TryAddAsync(Room room, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(room);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_rooms.TryAdd(room.RoomCode, room.Clone()));
    }

    public Task<Room?> GetAsync(string roomCode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_rooms.TryGetValue(roomCode, out Room? room) ? room.Clone() : null);
    }

    public Task<Room?> UpdateAsync(string roomCode, Action<Room> update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_updateGate)
        {
            if (!_rooms.TryGetValue(roomCode, out Room? existing))
                return Task.FromResult<Room?>(null);

            Room updated = existing.Clone();
            update(updated);
            updated.UpdatedAt = _timeProvider.GetUtcNow();
            updated.Version++;
            _rooms[roomCode] = updated;
            return Task.FromResult<Room?>(updated.Clone());
        }
    }

    public Task<IReadOnlyCollection<Room>> GetAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyCollection<Room> rooms = _rooms.Values.Select(room => room.Clone()).ToArray();
        return Task.FromResult(rooms);
    }

    public Task RemoveAsync(string roomCode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _rooms.TryRemove(roomCode, out _);
        return Task.CompletedTask;
    }
}
