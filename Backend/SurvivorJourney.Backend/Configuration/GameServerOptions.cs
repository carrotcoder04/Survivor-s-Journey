using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Configuration;

/// <summary>
/// Centralizes deployment-specific room and dedicated-server settings.
/// </summary>
public sealed class GameServerOptions
{
    public const string SectionName = "GameServer";

    public GameServerHostingMode HostingMode { get; init; } = GameServerHostingMode.Local;
    public string PublicBackendBaseUrl { get; init; } = "http://localhost:5080";
    public string DefaultPlayFabRegion { get; init; } = "SoutheastAsia";
    public int MaxPlayers { get; init; } = 4;
    public int AllocationTimeoutSeconds { get; init; } = 120;
    public int FusionStartupTimeoutSeconds { get; init; } = 60;
    public int EmptyRoomTimeoutSeconds { get; init; } = 300;
    public int JoinTicketLifetimeSeconds { get; init; } = 300;
    public int EndedRoomRetentionMinutes { get; init; } = 30;
    public int CleanupIntervalSeconds { get; init; } = 30;
    public string LocalServerExecutablePath { get; init; } = string.Empty;
    public int LocalServerPort { get; init; } = 27015;
    public Dictionary<string, string> PhotonRegionByPlayFabRegion { get; init; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SoutheastAsia"] = "asia"
    };
}
