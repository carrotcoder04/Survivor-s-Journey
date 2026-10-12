namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Contains the provider-neutral information required to allocate one server process.
/// </summary>
public sealed class GameServerAllocationRequest
{
    public required string ServerSessionId { get; init; }
    public required string PreferredPhotonRegion { get; init; }
    public required string SessionCookie { get; init; }
    public required GameServerSessionMetadata Metadata { get; init; }
    public required IReadOnlyList<string> InitialPlayers { get; init; }
}
