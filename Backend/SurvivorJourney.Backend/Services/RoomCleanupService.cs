using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Periodically expires rooms that never finish allocation and removes old transient room state.
/// </summary>
public sealed class RoomCleanupService : BackgroundService
{
    private readonly IRoomService _roomService;
    private readonly GameServerOptions _options;
    private readonly ILogger<RoomCleanupService> _logger;

    public RoomCleanupService(
        IRoomService roomService,
        IOptions<GameServerOptions> options,
        ILogger<RoomCleanupService> logger)
    {
        ArgumentNullException.ThrowIfNull(roomService);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        _roomService = roomService;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TimeSpan interval = TimeSpan.FromSeconds(Math.Max(5, _options.CleanupIntervalSeconds));
        using PeriodicTimer timer = new(interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await _roomService.RunCleanupAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogError(exception, "Room cleanup iteration failed.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutdown is expected and must not be reported as a background-service failure.
        }
    }
}
