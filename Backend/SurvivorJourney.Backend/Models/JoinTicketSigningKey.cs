namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Describes one signing key delivered only to an allocated dedicated server.
/// </summary>
public sealed class JoinTicketSigningKey
{
    public required string KeyId { get; init; }
    public required string Secret { get; init; }
}
