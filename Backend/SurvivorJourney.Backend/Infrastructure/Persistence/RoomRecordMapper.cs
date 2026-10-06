using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Infrastructure.Persistence;

/// <summary>
/// Maps the room application model to its MySQL persistence record.
/// </summary>
public static class RoomRecordMapper
{
    public static RoomRecord ToRecord(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        return new RoomRecord
        {
            Id = room.Id,
            RoomCode = room.RoomCode,
            PlayFabSessionId = room.PlayFabSessionId,
            CreatorUserId = room.CreatorUserId,
            HostingMode = room.HostingMode,
            ServerAllocationId = room.ServerAllocationId,
            PlayFabRegion = room.PlayFabRegion,
            PhotonRegion = room.PhotonRegion,
            ServerCallbackTokenHash = room.ServerCallbackTokenHash,
            Status = room.Status,
            MaxPlayers = room.MaxPlayers,
            PlayFabServerId = room.PlayFabServerId,
            PlayFabVmId = room.PlayFabVmId,
            ServerPublicIp = room.ServerPublicIp,
            ServerPort = room.ServerPort,
            FailureReason = room.FailureReason,
            CreatedAt = room.CreatedAt,
            ReadyAt = room.ReadyAt,
            MatchStartedAt = room.MatchStartedAt,
            EndedAt = room.EndedAt,
            UpdatedAt = room.UpdatedAt,
            Version = room.Version
        };
    }

    public static Room ToRoom(RoomRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new Room
        {
            Id = record.Id,
            RoomCode = record.RoomCode,
            PlayFabSessionId = record.PlayFabSessionId,
            CreatorUserId = record.CreatorUserId,
            HostingMode = record.HostingMode,
            ServerAllocationId = record.ServerAllocationId,
            PlayFabRegion = record.PlayFabRegion,
            PhotonRegion = record.PhotonRegion,
            ServerCallbackTokenHash = record.ServerCallbackTokenHash,
            Status = record.Status,
            MaxPlayers = record.MaxPlayers,
            PlayFabServerId = record.PlayFabServerId,
            PlayFabVmId = record.PlayFabVmId,
            ServerPublicIp = record.ServerPublicIp,
            ServerPort = record.ServerPort,
            FailureReason = record.FailureReason,
            CreatedAt = record.CreatedAt,
            ReadyAt = record.ReadyAt,
            MatchStartedAt = record.MatchStartedAt,
            EndedAt = record.EndedAt,
            UpdatedAt = record.UpdatedAt,
            Version = record.Version
        };
    }

    public static void ApplyMutableValues(Room room, RoomRecord record)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(record);
        record.PlayFabRegion = room.PlayFabRegion;
        record.PhotonRegion = room.PhotonRegion;
        record.Status = room.Status;
        record.PlayFabServerId = room.PlayFabServerId;
        record.PlayFabVmId = room.PlayFabVmId;
        record.ServerPublicIp = room.ServerPublicIp;
        record.ServerPort = room.ServerPort;
        record.FailureReason = room.FailureReason;
        record.ReadyAt = room.ReadyAt;
        record.MatchStartedAt = room.MatchStartedAt;
        record.EndedAt = room.EndedAt;
    }
}
