using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Reports Ready only when the backend can actually create a room: the join-ticket secret is
/// available, the public callback URL is valid and the local dedicated-server executable exists.
/// It does not prove Photon or the Unity server will start; that is reported per room via callbacks.
/// </summary>
public sealed class RoomBackendReadinessCheck : IHealthCheck
{
    private readonly IRoomJoinTicketService _joinTicketService;
    private readonly GameServerOptions _options;

    public RoomBackendReadinessCheck(
        IRoomJoinTicketService joinTicketService,
        IOptions<GameServerOptions> options)
    {
        _joinTicketService = joinTicketService;
        _options = options.Value;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        List<string> problems = [];
        if (!_joinTicketService.IsConfigured)
            problems.Add("ROOM_JOIN_TICKET_SECRET is not configured.");

        if (!Uri.TryCreate(_options.PublicBackendBaseUrl?.Trim(), UriKind.Absolute, out _))
            problems.Add("GameServer:PublicBackendBaseUrl is not an absolute URL.");

        if (string.IsNullOrWhiteSpace(_options.LocalServerExecutablePath))
            problems.Add("GameServer:LocalServerExecutablePath is not configured.");
        else if (!File.Exists(Path.GetFullPath(_options.LocalServerExecutablePath)))
            problems.Add("GameServer:LocalServerExecutablePath does not exist.");

        return Task.FromResult(problems.Count == 0
            ? HealthCheckResult.Healthy("Room backend can allocate local dedicated servers.")
            : HealthCheckResult.Unhealthy(string.Join(" ", problems)));
    }
}
