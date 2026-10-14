using Microsoft.AspNetCore.Mvc;
using SurvivorJourney.Backend.Dtos;
using SurvivorJourney.Backend.Services;

namespace SurvivorJourney.Backend.Controllers;

/// <summary>
/// Accepts authenticated lifecycle reports from allocated dedicated-server processes.
/// The X-Server-Ticket header carries the per-room callback credential issued at allocation.
/// </summary>
[ApiController]
[Route("api/server-callbacks")]
public sealed class ServerCallbacksController : ControllerBase
{
    private const string ServerTicketHeader = "X-Server-Ticket";

    private readonly IRoomService _roomService;

    public ServerCallbacksController(IRoomService roomService)
    {
        ArgumentNullException.ThrowIfNull(roomService);
        _roomService = roomService;
    }

    [HttpPost("fusion-starting")]
    public Task<IActionResult> FusionStarting(
        [FromBody] ServerFusionStartingRequest request,
        CancellationToken cancellationToken)
    {
        return ExecuteCallbackAsync(
            token => _roomService.ReportFusionStartingAsync(request, token, cancellationToken));
    }

    [HttpPost("fusion-ready")]
    public Task<IActionResult> FusionReady(
        [FromBody] ServerFusionReadyRequest request,
        CancellationToken cancellationToken)
    {
        return ExecuteCallbackAsync(
            token => _roomService.ReportFusionReadyAsync(request, token, cancellationToken));
    }

    [HttpPost("players")]
    public Task<IActionResult> Players(
        [FromBody] ServerPlayersRequest request,
        CancellationToken cancellationToken)
    {
        return ExecuteCallbackAsync(
            token => _roomService.ReportPlayersAsync(request, token, cancellationToken));
    }

    [HttpPost("match-started")]
    public Task<IActionResult> MatchStarted(
        [FromBody] ServerMatchStartedRequest request,
        CancellationToken cancellationToken)
    {
        return ExecuteCallbackAsync(
            token => _roomService.ReportMatchStartedAsync(request, token, cancellationToken));
    }

    [HttpPost("ended")]
    public Task<IActionResult> Ended(
        [FromBody] ServerEndedRequest request,
        CancellationToken cancellationToken)
    {
        return ExecuteCallbackAsync(
            token => _roomService.ReportEndedAsync(request, token, cancellationToken));
    }

    [HttpPost("failed")]
    public Task<IActionResult> Failed(
        [FromBody] ServerFailedRequest request,
        CancellationToken cancellationToken)
    {
        return ExecuteCallbackAsync(
            token => _roomService.ReportFailedAsync(request, token, cancellationToken));
    }

    private async Task<IActionResult> ExecuteCallbackAsync(
        Func<string, Task<ServerCallbackResult>> callback)
    {
        string ticket = Request.Headers[ServerTicketHeader].ToString();
        if (string.IsNullOrWhiteSpace(ticket))
            return Unauthorized();

        ServerCallbackResult result = await callback(ticket);
        return result switch
        {
            ServerCallbackResult.Accepted => NoContent(),
            ServerCallbackResult.NotFound => NotFound(),
            ServerCallbackResult.Unauthorized => Unauthorized(),
            _ => Conflict()
        };
    }
}
