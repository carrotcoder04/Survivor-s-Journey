namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Carries a verified player identity or the reason authentication could not complete.
/// </summary>
public sealed class PlayerAuthenticationResult
{
    public required PlayerAuthenticationStatus Status { get; init; }
    public AuthenticatedPlayer? Player { get; init; }

    public static PlayerAuthenticationResult Authenticated(AuthenticatedPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new PlayerAuthenticationResult
        {
            Status = PlayerAuthenticationStatus.Authenticated,
            Player = player
        };
    }

    public static PlayerAuthenticationResult Failed(PlayerAuthenticationStatus status)
    {
        return new PlayerAuthenticationResult { Status = status };
    }
}
