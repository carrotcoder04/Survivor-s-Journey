namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Describes an authentication outcome without exposing credential details.
/// </summary>
public enum PlayerAuthenticationStatus
{
    Authenticated,
    MissingCredential,
    InvalidCredential,
    ProviderUnavailable
}
