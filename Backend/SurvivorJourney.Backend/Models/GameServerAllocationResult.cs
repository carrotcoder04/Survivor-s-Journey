namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Describes the server instance selected by a hosting provider.
/// </summary>
public sealed class GameServerAllocationResult
{
    public required string SessionId { get; init; }
    public required string Region { get; init; }
    public string? ServerId { get; init; }
    public string? VmId { get; init; }
    public string? PublicIpAddress { get; init; }
    public int? Port { get; init; }
}
