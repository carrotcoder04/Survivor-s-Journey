namespace SurvivorJourney.Backend.Dtos;

/// <summary>
/// Marks a room as ended when its dedicated server finishes. A server that finished a match also
/// reports its authoritative result; rooms that end before a match (empty lobby) omit it.
/// </summary>
public sealed class ServerEndedRequest
{
    public string RoomCode { get; init; } = string.Empty;
    public string ServerId { get; init; } = string.Empty;
    public string ServerSessionId { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public ServerMatchResultDto? Result { get; init; }
}

public sealed class ServerMatchResultDto
{
    public string Outcome { get; init; } = string.Empty;
    public int WavesCleared { get; init; }
    public int TeamLevel { get; init; }
    public List<ServerPlayerRewardDto> Rewards { get; init; } = [];
}

public sealed class ServerPlayerRewardDto
{
    public string UserId { get; init; } = string.Empty;
    public int Gold { get; init; }
    public List<ServerRewardItemDto> Items { get; init; } = [];
}

public sealed class ServerRewardItemDto
{
    public string Kind { get; init; } = string.Empty;
    public string Tier { get; init; } = string.Empty;
    public int Amount { get; init; }
}
