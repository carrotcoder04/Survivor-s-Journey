using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SurvivorJourney.Backend.Dtos;
using SurvivorJourney.Backend.Models;
using SurvivorJourney.Backend.Services;

namespace SurvivorJourney.Backend.Controllers;

/// <summary>
/// Provides public room creation and room-status APIs for Unity clients.
/// </summary>
[ApiController]
[Route("api/rooms")]
public sealed class RoomsController : AuthenticatedControllerBase
{
    private readonly IRoomService _roomService;

    public RoomsController(IRoomService roomService, IPlayerAuthenticator playerAuthenticator)
        : base(playerAuthenticator)
    {
        ArgumentNullException.ThrowIfNull(roomService);
        _roomService = roomService;
    }

    [HttpPost]
    [EnableRateLimiting("room-create")]
    [ProducesResponseType(typeof(CreateRoomResponse), StatusCodes.Status202Accepted)]
    public async Task<ActionResult<CreateRoomResponse>> CreateRoom(
        [FromBody] CreateRoomRequest request,
        CancellationToken cancellationToken)
    {
        PlayerAuthenticationResult authentication = await AuthenticatePlayerAsync(cancellationToken);
        if (authentication.Player == null)
            return CreateAuthenticationFailure(authentication.Status);

        try
        {
            Room room = await _roomService.CreateAsync(request, authentication.Player, cancellationToken);
            CreateRoomResponse response = new()
            {
                RoomCode = room.RoomCode,
                Status = room.Status,
                PhotonRegion = room.PhotonRegion,
                MaxPlayers = room.MaxPlayers
            };
            return AcceptedAtAction(nameof(GetRoom), new { roomCode = room.RoomCode }, response);
        }
        catch (ArgumentException exception)
        {
            ValidationProblemDetails details = new(new Dictionary<string, string[]>
            {
                [exception.ParamName ?? "request"] = [exception.Message]
            });
            return BadRequest(details);
        }
        catch (RoomAllocationException)
        {
            return Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: "Dedicated server allocation failed.");
        }
    }

    [HttpGet("{roomCode}")]
    [EnableRateLimiting("room-status")]
    [ProducesResponseType(typeof(GetRoomResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GetRoomResponse>> GetRoom(
        string roomCode,
        CancellationToken cancellationToken)
    {
        PlayerAuthenticationResult authentication = await AuthenticatePlayerAsync(cancellationToken);
        if (authentication.Player == null)
            return CreateAuthenticationFailure(authentication.Status);

        Room? room = await _roomService.GetAsync(roomCode, cancellationToken);
        if (room == null)
            return NotFound();

        GetRoomResponse response = new()
        {
            RoomCode = room.RoomCode,
            Status = room.Status,
            PhotonRegion = room.Status is RoomStatus.Ready or RoomStatus.InGame ? room.PhotonRegion : null,
            MaxPlayers = room.MaxPlayers,
            FailureReason = room.Status == RoomStatus.Failed ? room.FailureReason : null,
            JoinTicket = null
        };
        return Ok(response);
    }

    [HttpPost("{roomCode}/join")]
    [EnableRateLimiting("room-join")]
    [ProducesResponseType(typeof(JoinRoomResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<JoinRoomResponse>> JoinRoom(
        string roomCode,
        [FromBody] JoinRoomRequest request,
        CancellationToken cancellationToken)
    {
        PlayerAuthenticationResult authentication = await AuthenticatePlayerAsync(cancellationToken);
        if (authentication.Player == null)
            return CreateAuthenticationFailure(authentication.Status);

        try
        {
            JoinTicketResult result = await _roomService.CreateJoinTicketAsync(
                roomCode,
                authentication.Player,
                request.DisplayName,
                cancellationToken);
            return result.Status switch
            {
                JoinTicketStatus.Issued => Ok(new JoinRoomResponse
                {
                    RoomCode = roomCode.Trim(),
                    PhotonRegion = result.PhotonRegion!,
                    JoinTicket = result.Ticket!
                }),
                JoinTicketStatus.RoomNotFound => NotFound(),
                _ => CreateJoinConflict(result.Status)
            };
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                [exception.ParamName ?? "request"] = [exception.Message]
            }));
        }
    }

    /// <summary>
    /// 409 responses carry a stable machine-readable "code" so the client can show the real reason.
    /// </summary>
    private ObjectResult CreateJoinConflict(JoinTicketStatus status)
    {
        (string code, string title) = status switch
        {
            JoinTicketStatus.RoomFull => ("RoomFull", "The room is full."),
            JoinTicketStatus.MatchStarted => ("MatchStarted", "The match has already started."),
            JoinTicketStatus.RoomClosed => ("RoomClosed", "The room has ended."),
            _ => ("RoomNotReady", "The room is not ready for players yet.")
        };
        ProblemDetails details = new()
        {
            Status = StatusCodes.Status409Conflict,
            Title = title
        };
        details.Extensions["code"] = code;
        return Conflict(details);
    }
}
