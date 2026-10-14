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

    /// <summary>SHA-256 of the per-room callback credential handed to the allocated server.</summary>
    public string CallbackCredentialHash { get; set; } = string.Empty;
    public DateTimeOffset CallbackCredentialExpiresAt { get; set; }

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

    /// <summary>Users the dedicated server last reported as connected (server-authoritative).</summary>
    public List<string> ConnectedUserIds { get; set; } = [];

    /// <summary>Users who received a join ticket but are not yet reported as connected, with reservation expiry.</summary>
    public Dictionary<string, DateTimeOffset> JoinReservations { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Every user the server ever reported in this room; only they can receive match rewards.</summary>
    public HashSet<string> ParticipantUserIds { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Server-reported match outcome. Transient like the room itself; not a player progression store.</summary>
    public MatchResult? MatchResult { get; set; }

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
            CallbackCredentialHash = CallbackCredentialHash,
            CallbackCredentialExpiresAt = CallbackCredentialExpiresAt,
            WorkerId = WorkerId,
            ServerPublicIp = ServerPublicIp,
            ServerPort = ServerPort,
            FailureReason = FailureReason,
            CreatedAt = CreatedAt,
            ReadyAt = ReadyAt,
            MatchStartedAt = MatchStartedAt,
            EndedAt = EndedAt,
            UpdatedAt = UpdatedAt,
            Version = Version,
            ConnectedUserIds = [.. ConnectedUserIds],
            JoinReservations = new Dictionary<string, DateTimeOffset>(JoinReservations, StringComparer.Ordinal),
            ParticipantUserIds = new HashSet<string>(ParticipantUserIds, StringComparer.Ordinal),
            MatchResult = MatchResult?.Clone()
        };
    }
}
