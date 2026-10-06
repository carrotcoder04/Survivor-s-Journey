using Microsoft.AspNetCore.Mvc;
using SurvivorJourney.Backend.Models;
using SurvivorJourney.Backend.Services;

namespace SurvivorJourney.Backend.Controllers;

/// <summary>
/// Centralizes player-credential extraction and safe HTTP failure mapping for room APIs.
/// </summary>
public abstract class AuthenticatedControllerBase : ControllerBase
{
    private const string SessionTicketHeader = "X-PlayFab-SessionTicket";

    private readonly IPlayerAuthenticator _playerAuthenticator;

    protected AuthenticatedControllerBase(IPlayerAuthenticator playerAuthenticator)
    {
        ArgumentNullException.ThrowIfNull(playerAuthenticator);
        _playerAuthenticator = playerAuthenticator;
    }

    protected Task<PlayerAuthenticationResult> AuthenticatePlayerAsync(CancellationToken cancellationToken)
    {
        string credential = Request.Headers[SessionTicketHeader].ToString();
        return _playerAuthenticator.AuthenticateAsync(credential, cancellationToken);
    }

    protected static ActionResult CreateAuthenticationFailure(PlayerAuthenticationStatus status)
    {
        return status == PlayerAuthenticationStatus.ProviderUnavailable
            ? new ObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "Player authentication is temporarily unavailable."
            }) { StatusCode = StatusCodes.Status503ServiceUnavailable }
            : new UnauthorizedResult();
    }
}
