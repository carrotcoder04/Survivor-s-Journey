using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SurvivorJourney.Backend.Models;
using SurvivorJourney.Backend.Repositories;

namespace SurvivorJourney.Backend.Infrastructure.Persistence;

/// <summary>
/// Persists room lifecycle state in MySQL with optimistic concurrency handling.
/// </summary>
public sealed class MySqlRoomRepository : IRoomRepository
{
    private const int MaximumConcurrencyAttempts = 3;

    private readonly IDbContextFactory<RoomDbContext> _contextFactory;

    public MySqlRoomRepository(IDbContextFactory<RoomDbContext> contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        _contextFactory = contextFactory;
    }

    public async Task<bool> TryAddAsync(Room room, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(room);
        await using RoomDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        RoomRecord record = RoomRecordMapper.ToRecord(room);
        context.Rooms.Add(record);
        context.ServerAllocations.Add(new ServerAllocationRecord
        {
            Id = room.ServerAllocationId,
            RoomId = room.Id,
            Provider = room.HostingMode,
            ProviderSessionId = room.PlayFabSessionId,
            State = room.Status.ToString(),
            CreatedAt = room.CreatedAt,
            UpdatedAt = room.UpdatedAt
        });

        try
        {
            // EF Core encloses both inserts in one database transaction.
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return false;
        }
    }

    public async Task<Room?> GetAsync(string roomCode, CancellationToken cancellationToken)
    {
        await using RoomDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        RoomRecord? record = await context.Rooms
            .AsNoTracking()
            .SingleOrDefaultAsync(room => room.RoomCode == roomCode, cancellationToken);
        return record == null ? null : RoomRecordMapper.ToRoom(record);
    }

    public Task<Room?> UpdateAsync(
        string roomCode,
        Action<Room> update,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        return UpdateWithConcurrencyRetryAsync(roomCode, update, cancellationToken);
    }

    public async Task<IReadOnlyCollection<Room>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using RoomDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        List<RoomRecord> records = await context.Rooms.AsNoTracking().ToListAsync(cancellationToken);
        return records.Select(RoomRecordMapper.ToRoom).ToArray();
    }

    public async Task RemoveAsync(string roomCode, CancellationToken cancellationToken)
    {
        await using RoomDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        RoomRecord? record = await context.Rooms
            .SingleOrDefaultAsync(room => room.RoomCode == roomCode, cancellationToken);
        if (record == null)
            return;

        context.Rooms.Remove(record);
        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task<Room?> UpdateWithConcurrencyRetryAsync(
        string roomCode,
        Action<Room> update,
        CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt < MaximumConcurrencyAttempts; attempt++)
        {
            await using RoomDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken);
            RoomRecord? record = await context.Rooms
                .SingleOrDefaultAsync(room => room.RoomCode == roomCode, cancellationToken);
            if (record == null)
                return null;

            Room room = RoomRecordMapper.ToRoom(record);
            update(room);
            RoomRecordMapper.ApplyMutableValues(room, record);
            DateTimeOffset updatedAt = DateTimeOffset.UtcNow;
            record.UpdatedAt = updatedAt;
            record.Version++;
            await SynchronizeRelatedRecordsAsync(context, record, updatedAt, cancellationToken);

            try
            {
                // Room, allocation, and match changes commit atomically here.
                await context.SaveChangesAsync(cancellationToken);
                return RoomRecordMapper.ToRoom(record);
            }
            catch (DbUpdateConcurrencyException) when (attempt + 1 < MaximumConcurrencyAttempts)
            {
                // Read the latest durable state and rerun the domain update.
            }
        }

        throw new InvalidOperationException($"Room '{roomCode}' could not be updated after concurrent changes.");
    }

    private static bool IsUniqueViolation(DbUpdateException exception)
    {
        return exception.InnerException is MySqlException { Number: 1062 };
    }

    private static async Task SynchronizeRelatedRecordsAsync(
        RoomDbContext context,
        RoomRecord room,
        DateTimeOffset updatedAt,
        CancellationToken cancellationToken)
    {
        ServerAllocationRecord? allocation = await context.ServerAllocations
            .SingleOrDefaultAsync(item => item.Id == room.ServerAllocationId, cancellationToken);
        if (allocation == null)
            throw new InvalidOperationException($"Room '{room.RoomCode}' is missing its server allocation record.");

        allocation.State = room.Status.ToString();
        allocation.UpdatedAt = updatedAt;

        if (room.Status is RoomStatus.InGame or RoomStatus.Ended or RoomStatus.Failed)
        {
            MatchRecord? match = await context.Matches
                .SingleOrDefaultAsync(item => item.RoomId == room.Id && item.EndedAt == null, cancellationToken);
            if (match == null && room.MatchStartedAt.HasValue)
            {
                match = new MatchRecord
                {
                    Id = Guid.NewGuid(),
                    RoomId = room.Id,
                    StartedAt = room.MatchStartedAt.Value,
                    ServerId = room.PlayFabServerId
                };
                context.Matches.Add(match);
            }

            if (match != null && room.Status is RoomStatus.Ended or RoomStatus.Failed)
            {
                match.EndedAt = room.EndedAt ?? updatedAt;
                match.Result = room.FailureReason ?? room.Status.ToString();
            }
        }
    }
}
