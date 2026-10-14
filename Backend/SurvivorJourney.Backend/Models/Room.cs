namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Holds one room's orchestration state without storing any plaintext server secret.
/// </summary>
public sealed class Room
{
    public required Guid Id { get; init; }
    public required string RoomCode { get; init; }
    public required string ServerSessionId { get; init; }
    public required string CreatorUserId { get; init; }
    public required Guid ServerAllocationId { get; init; }
    public required string PhotonRegion { get; set; }
    public RoomStatus Status { get; set; }
    public int MaxPlayers { get; init; }
    public required string ServerId { get; init; }
    public string? WorkerId { get; set; }
    public string? ServerPublicIp { get; set; }
    public int? ServerPort { get; set; }
    public string? FailureReason { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ReadyAt { get; set; }
    public DateTimeOffset? MatchStartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long Version { get; set; }

    public Room Clone()
    {
        return new Room
        {
            Id = Id,
            RoomCode = RoomCode,
            ServerSessionId = ServerSessionId,
            CreatorUserId = CreatorUserId,
            ServerAllocationId = ServerAllocationId,
            PhotonRegion = PhotonRegion,
            Status = Status,
            MaxPlayers = MaxPlayers,
            ServerId = ServerId,
            WorkerId = WorkerId,
            ServerPublicIp = ServerPublicIp,
            ServerPort = ServerPort,
            FailureReason = FailureReason,
            CreatedAt = CreatedAt,
            ReadyAt = ReadyAt,
            MatchStartedAt = MatchStartedAt,
            EndedAt = EndedAt,
            UpdatedAt = UpdatedAt,
            Version = Version
        };
    }
}
