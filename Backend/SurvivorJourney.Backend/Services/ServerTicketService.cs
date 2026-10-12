using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;
using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Uses a process-local HMAC secret to authorize one local dedicated server.
/// </summary>
public sealed class ServerTicketService : IServerTicketService
{
    private readonly byte[] _secret;

    public ServerTicketService(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        string configuredSecret = configuration["SERVER_TICKET_SECRET"] ?? string.Empty;
        if (string.IsNullOrWhiteSpace(configuredSecret))
        {
            if (!environment.IsDevelopment())
                throw new InvalidOperationException("SERVER_TICKET_SECRET must be configured outside Development.");

            configuredSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        }

        ValidationSecret = configuredSecret;
        _secret = Encoding.UTF8.GetBytes(configuredSecret);
    }

    public string ValidationSecret { get; }

    public string Create(ServerTicketClaims claims)
    {
        ArgumentNullException.ThrowIfNull(claims);
        string payload = CreatePayload(claims);
        byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
        byte[] signature = HMACSHA256.HashData(_secret, payloadBytes);
        return ToBase64Url(payloadBytes) + "." + ToBase64Url(signature);
    }

    public bool IsValid(string ticket, string serverId, string roomCode, string serverSessionId)
    {
        if (!TryRead(ticket, out ServerTicketClaims? claims, out byte[] payload, out byte[] signature)
            || claims == null
            || !FixedTimeEquals(signature, HMACSHA256.HashData(_secret, payload)))
        {
            return false;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return claims.ExpiresAtUnixSeconds >= now
            && claims.IssuedAtUnixSeconds <= now + 30
            && claims.ExpiresAtUnixSeconds > claims.IssuedAtUnixSeconds
            && string.Equals(claims.ServerId, serverId, StringComparison.Ordinal)
            && string.Equals(claims.RoomCode, roomCode, StringComparison.Ordinal)
            && string.Equals(claims.ServerSessionId, serverSessionId, StringComparison.Ordinal);
    }

    private static bool TryRead(string ticket, out ServerTicketClaims? claims, out byte[] payload, out byte[] signature)
    {
        claims = null;
        payload = Array.Empty<byte>();
        signature = Array.Empty<byte>();
        if (string.IsNullOrWhiteSpace(ticket))
            return false;

        string[] parts = ticket.Split('.');
        if (parts.Length != 2)
            return false;

        try
        {
            payload = FromBase64Url(parts[0]);
            signature = FromBase64Url(parts[1]);
            string[] values = Encoding.UTF8.GetString(payload).Split('|');
            if (values.Length != 5
                || !long.TryParse(values[3], out long issuedAt)
                || !long.TryParse(values[4], out long expiresAt))
            {
                return false;
            }

            claims = new ServerTicketClaims
            {
                ServerId = values[0],
                RoomCode = values[1],
                ServerSessionId = values[2],
                IssuedAtUnixSeconds = issuedAt,
                ExpiresAtUnixSeconds = expiresAt
            };
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string CreatePayload(ServerTicketClaims claims)
    {
        return string.Join("|", claims.ServerId, claims.RoomCode, claims.ServerSessionId,
            claims.IssuedAtUnixSeconds, claims.ExpiresAtUnixSeconds);
    }

    private static bool FixedTimeEquals(byte[] left, byte[] right)
    {
        return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
    }

    private static string ToBase64Url(byte[] value)
    {
        return Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static byte[] FromBase64Url(string value)
    {
        string base64 = value.Replace('-', '+').Replace('_', '/');
        int padding = (4 - base64.Length % 4) % 4;
        return Convert.FromBase64String(base64.PadRight(base64.Length + padding, '='));
    }
}
