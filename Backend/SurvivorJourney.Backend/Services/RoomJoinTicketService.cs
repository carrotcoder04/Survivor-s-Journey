using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;
using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// HMAC-signs short-lived Fusion admission tickets without persisting a ticket per player.
/// </summary>
public sealed class RoomJoinTicketService : IRoomJoinTicketService
{
    private const int TicketVersion = 1;

    private readonly IReadOnlyList<JoinTicketSigningKey> _validationKeys;
    private readonly JoinTicketSigningKey _activeKey;
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    public RoomJoinTicketService(
        IConfiguration configuration,
        IHostEnvironment environment,
        IOptions<GameServerOptions> gameServerOptions)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(gameServerOptions);

        string activeKeyId = configuration["RoomJoinTicket:ActiveKeyId"]?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(activeKeyId))
            activeKeyId = "current";

        string activeSecret = configuration["ROOM_JOIN_TICKET_SECRET"] ?? string.Empty;
        bool localHosting = gameServerOptions.Value.HostingMode == GameServerHostingMode.Local;
        if (string.IsNullOrWhiteSpace(activeSecret) && (environment.IsDevelopment() || localHosting))
            activeSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        _activeKey = new JoinTicketSigningKey
        {
            KeyId = activeKeyId,
            Secret = activeSecret
        };

        List<JoinTicketSigningKey> keys = [_activeKey];
        string previousKeyId = configuration["RoomJoinTicket:PreviousKeyId"]?.Trim() ?? string.Empty;
        string previousSecret = configuration["ROOM_JOIN_TICKET_PREVIOUS_SECRET"] ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(previousKeyId) && !string.IsNullOrWhiteSpace(previousSecret))
        {
            keys.Add(new JoinTicketSigningKey
            {
                KeyId = previousKeyId,
                Secret = previousSecret
            });
        }

        _validationKeys = keys;
    }

    public IReadOnlyList<JoinTicketSigningKey> GetServerValidationKeys()
    {
        if (string.IsNullOrWhiteSpace(_activeKey.Secret))
        {
            throw new InvalidOperationException(
                "ROOM_JOIN_TICKET_SECRET must be configured outside Development before rooms can be allocated.");
        }

        return _validationKeys;
    }

    public string Create(RoomJoinTicketClaims claims, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(claims);
        if (lifetime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(lifetime));

        GetServerValidationKeys();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        RoomJoinTicketClaims signedClaims = new()
        {
            Version = TicketVersion,
            KeyId = _activeKey.KeyId,
            RoomCode = claims.RoomCode,
            PlayFabSessionId = claims.PlayFabSessionId,
            UserId = claims.UserId,
            DisplayName = claims.DisplayName,
            Nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
            IssuedAtUnixSeconds = now.ToUnixTimeSeconds(),
            ExpiresAtUnixSeconds = now.Add(lifetime).ToUnixTimeSeconds()
        };

        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(signedClaims, _jsonOptions);
        byte[] signature = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(_activeKey.Secret),
            payload);
        return string.Concat(ToBase64Url(payload), ".", ToBase64Url(signature));
    }

    private static string ToBase64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
