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

        Room? room = await _roomService.GetAsync(roomCode, cancellationToken);
        if (room == null)
            return NotFound();

        try
        {
            string ticket = _roomService.CreateJoinTicket(room, authentication.Player, request.DisplayName);
            return Ok(new JoinRoomResponse
            {
                RoomCode = room.RoomCode,
                PhotonRegion = room.PhotonRegion,
                JoinTicket = ticket
            });
        }
        catch (InvalidOperationException)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The room is not accepting new players."
            });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                [exception.ParamName ?? "request"] = [exception.Message]
            }));
        }
    }
}
