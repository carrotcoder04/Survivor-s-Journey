namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Represents the server-verified identity allowed to request room operations.
/// </summary>
public sealed class AuthenticatedPlayer
{
    public required string UserId { get; init; }
}
