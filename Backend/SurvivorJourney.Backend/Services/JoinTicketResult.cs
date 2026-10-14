namespace SurvivorJourney.Backend.Services;

public enum JoinTicketStatus
{
    Issued,
    RoomNotFound,
    RoomNotReady,
    MatchStarted,
    RoomClosed,
    RoomFull
}

/// <summary>
/// Outcome of a join-ticket request after the backend checked room state and capacity.
/// </summary>
public sealed class JoinTicketResult
{
    public required JoinTicketStatus Status { get; init; }
    public string? Ticket { get; init; }
    public string? PhotonRegion { get; init; }

    public static JoinTicketResult Failed(JoinTicketStatus status) => new() { Status = status };
}
