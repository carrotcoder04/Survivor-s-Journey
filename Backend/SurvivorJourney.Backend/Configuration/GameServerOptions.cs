namespace SurvivorJourney.Backend.Configuration;

/// <summary>
/// Centralizes deployment-specific room and dedicated-server settings.
/// </summary>
public sealed class GameServerOptions
{
    public const string SectionName = "GameServer";

    public string PublicBackendBaseUrl { get; init; } = "http://localhost:5080";
    public string DefaultPhotonRegion { get; init; } = "asia";
    public int MaxPlayers { get; init; } = 4;
    public int AllocationTimeoutSeconds { get; init; } = 120;
    public int FusionStartupTimeoutSeconds { get; init; } = 60;
    public int EmptyRoomTimeoutSeconds { get; init; } = 300;
    public int JoinTicketLifetimeSeconds { get; init; } = 300;
    public int ServerTicketLifetimeSeconds { get; init; } = 180;
    public int EndedRoomRetentionMinutes { get; init; } = 30;
    public int CleanupIntervalSeconds { get; init; } = 30;
    public string LocalServerExecutablePath { get; init; } = string.Empty;
    public int LocalServerPort { get; init; } = 27015;
    public Dictionary<string, string> PhotonRegionByHostingRegion { get; init; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["asia"] = "asia"
    };
}
