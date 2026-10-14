using System.Threading.RateLimiting;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Builds fixed-window partitions keyed by the caller's player id (prototype identity) or IP.
/// A malformed id is not trusted as a key, so random headers cannot mint unlimited partitions
/// beyond what the IP fallback already allows.
/// </summary>
public static class PlayerRateLimitPartition
{
    private const string PlayerIdHeader = "X-Player-Id";

    public static RateLimitPartition<string> Create(HttpContext context, string policy, int permitsPerMinute)
    {
        string partitionKey = policy + ":" + ResolveCallerKey(context);
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, permitsPerMinute),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }

    internal static string ResolveCallerKey(HttpContext context)
    {
        string playerId = context.Request.Headers[PlayerIdHeader].ToString().Trim();
        if (playerId.Length == 32 && playerId.All(Uri.IsHexDigit))
            return "player:" + playerId.ToLowerInvariant();

        return "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
    }
}
