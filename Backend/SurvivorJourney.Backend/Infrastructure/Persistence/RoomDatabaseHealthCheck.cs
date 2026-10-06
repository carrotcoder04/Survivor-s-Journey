using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SurvivorJourney.Backend.Infrastructure.Persistence;

/// <summary>
/// Reports whether the authoritative room database is reachable.
/// </summary>
public sealed class RoomDatabaseHealthCheck : IHealthCheck
{
    private readonly IDbContextFactory<RoomDbContext> _contextFactory;

    public RoomDatabaseHealthCheck(IDbContextFactory<RoomDbContext> contextFactory)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        _contextFactory = contextFactory;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using RoomDbContext database = await _contextFactory
                .CreateDbContextAsync(cancellationToken);
            bool canConnect = await database.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("The room database cannot be reached.");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy(
                "The room database health check failed.",
                exception);
        }
    }
}
