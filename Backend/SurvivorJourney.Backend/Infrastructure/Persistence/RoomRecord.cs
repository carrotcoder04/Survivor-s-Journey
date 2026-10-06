using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Infrastructure.Persistence;

/// <summary>
/// Stores one durable room lifecycle record in MySQL.
/// </summary>
public sealed class RoomRecord
{
    public Guid Id { get; set; }
    public string RoomCode { get; set; } = string.Empty;
    public string PlayFabSessionId { get; set; } = string.Empty;
    public string CreatorUserId { get; set; } = string.Empty;
    public string HostingMode { get; set; } = string.Empty;
    public Guid ServerAllocationId { get; set; }
    public string PlayFabRegion { get; set; } = string.Empty;
    public string PhotonRegion { get; set; } = string.Empty;
    public string ServerCallbackTokenHash { get; set; } = string.Empty;
    public RoomStatus Status { get; set; }
    public int MaxPlayers { get; set; }
    public string? PlayFabServerId { get; set; }
    public string? PlayFabVmId { get; set; }
    public string? ServerPublicIp { get; set; }
    public int? ServerPort { get; set; }
    public string? FailureReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadyAt { get; set; }
    public DateTimeOffset? MatchStartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long Version { get; set; }
    public ICollection<RoomPlayerRecord> Players { get; } = new List<RoomPlayerRecord>();
    public ICollection<ServerAllocationRecord> ServerAllocations { get; } = new List<ServerAllocationRecord>();
    public ICollection<MatchRecord> Matches { get; } = new List<MatchRecord>();
}
