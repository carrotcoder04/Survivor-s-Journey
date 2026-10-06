using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Verifies client credentials and returns only backend-authoritative identity data.
/// </summary>
public interface IPlayerAuthenticator
{
    Task<PlayerAuthenticationResult> AuthenticateAsync(
        string? credential,
        CancellationToken cancellationToken);
}
