using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Validates the installation-scoped player identity sent by the Unity client.
/// </summary>
public sealed class LocalPlayerAuthenticator : IPlayerAuthenticator
{
    public Task<PlayerAuthenticationResult> AuthenticateAsync(
        string? credential,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(credential))
            return Task.FromResult(PlayerAuthenticationResult.Failed(PlayerAuthenticationStatus.MissingCredential));

        string playerId = credential.Trim();
        if (playerId.Length != 32 || !playerId.All(Uri.IsHexDigit))
            return Task.FromResult(PlayerAuthenticationResult.Failed(PlayerAuthenticationStatus.InvalidCredential));

        return Task.FromResult(PlayerAuthenticationResult.Authenticated(new AuthenticatedPlayer
        {
            UserId = playerId
        }));
    }
}
