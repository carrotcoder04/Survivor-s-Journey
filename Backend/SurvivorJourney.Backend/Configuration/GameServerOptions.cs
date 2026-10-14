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
    public int JoinTicketLifetimeSeconds { get; init; } = 120;

    /// <summary>
    /// A room that stays Ready (lobby, match never started) longer than this is failed and its server released.
    /// Must be longer than EmptyRoomTimeoutSeconds so the server can end the room normally first.
    /// </summary>
    public int ReadyRoomTimeoutSeconds { get; init; } = 1800;

    /// <summary>
    /// A room that stays InGame longer than this is failed and its server released.
    /// </summary>
    public int InGameTimeoutMinutes { get; init; } = 90;

    /// <summary>
    /// Lifetime of the per-room callback credential. It is bound to one room/session and must
    /// outlive the longest possible room (Ready timeout + InGame timeout) so lifecycle callbacks
    /// never expire mid-match.
    /// </summary>
    public int ServerCallbackCredentialLifetimeMinutes { get; init; } = 180;

    /// <summary>
    /// Grace period before a room whose local server process exited without a callback is failed.
    /// </summary>
    public int ServerProcessExitGraceSeconds { get; init; } = 15;

    /// <summary>
    /// After the server itself reports ended/failed it is given this long to shut Fusion down
    /// (disconnecting clients cleanly) and exit before its allocation is force-released. 0 = immediately.
    /// </summary>
    public int ServerShutdownGraceSeconds { get; init; } = 15;

    public int EndedRoomRetentionMinutes { get; init; } = 30;
    public int CleanupIntervalSeconds { get; init; } = 30;
    public string LocalServerExecutablePath { get; init; } = string.Empty;
    public int LocalServerPort { get; init; } = 27015;
    public Dictionary<string, string> PhotonRegionByHostingRegion { get; init; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["asia"] = "asia"
    };
}
