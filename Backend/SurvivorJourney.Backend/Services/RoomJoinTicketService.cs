using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;
using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// HMAC-signs short-lived Fusion admission tickets without persisting a ticket per player.
/// Each room gets its own signing key derived from the backend secret, so a compromised
/// server process can only mint tickets for its own room/session.
/// </summary>
public sealed class RoomJoinTicketService : IRoomJoinTicketService
{
    private const byte TicketVersion = 2;
    private const int NonceBytes = 8;
    private const int MacBytes = 16;
    private const int MaxIdentityBytes = 64;
    private const int MaxUserBytes = 48;

    private readonly IReadOnlyList<JoinTicketSigningKey> _validationKeys;
    private readonly JoinTicketSigningKey _activeKey;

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
        if (string.IsNullOrWhiteSpace(activeSecret) && environment.IsDevelopment())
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

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_activeKey.Secret);

    public IReadOnlyList<JoinTicketSigningKey> GetServerValidationKeys(string roomCode, string serverSessionId)
    {
        EnsureConfigured();
        // Index order must match the keyIndex byte written by Create(): 0 = active key.
        return _validationKeys
            .Select(key => new JoinTicketSigningKey
            {
                KeyId = key.KeyId,
                Secret = DeriveRoomKey(key.Secret, roomCode, serverSessionId)
            })
            .ToArray();
    }

    /// <summary>
    /// Derives the per-room key handed to the dedicated server. The server uses it exactly like a
    /// plain secret, so the Unity validator does not need to know about derivation.
    /// </summary>
    internal static string DeriveRoomKey(string backendSecret, string roomCode, string serverSessionId)
    {
        byte[] info = Encoding.UTF8.GetBytes("sj-join-ticket-room-key|" + roomCode + "|" + serverSessionId);
        byte[] derived = HMACSHA256.HashData(Encoding.UTF8.GetBytes(backendSecret), info);
        return Convert.ToBase64String(derived);
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException(
                "ROOM_JOIN_TICKET_SECRET must be configured outside Development before rooms can be allocated.");
        }
    }

    /// <summary>
    /// Builds a compact binary ticket that fits Fusion's 128-byte connection token.
    /// Layout: version(1) keyIndex(1) expires(4, BE) nonce(8) userLen(1) user nameLen(1) name mac(16).
    /// Room code and server session are bound into the MAC but not transmitted; the server
    /// supplies its own values when verifying.
    /// </summary>
    public string Create(RoomJoinTicketClaims claims, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(claims);
        if (lifetime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(lifetime));

        EnsureConfigured();
        byte[] user = Encoding.UTF8.GetBytes(claims.UserId);
        if (user.Length is 0 or > MaxUserBytes)
            throw new InvalidOperationException($"userId must be 1-{MaxUserBytes} UTF-8 bytes to fit a join ticket.");

        byte[] name = TrimUtf8(claims.DisplayName, MaxIdentityBytes - user.Length);
        uint expires = (uint)DateTimeOffset.UtcNow.Add(lifetime).ToUnixTimeSeconds();

        using MemoryStream body = new();
        body.WriteByte(TicketVersion);
        body.WriteByte(0); // Index 0 is always the active key in GetServerValidationKeys().
        body.Write([(byte)(expires >> 24), (byte)(expires >> 16), (byte)(expires >> 8), (byte)expires]);
        body.Write(RandomNumberGenerator.GetBytes(NonceBytes));
        body.WriteByte((byte)user.Length);
        body.Write(user);
        body.WriteByte((byte)name.Length);
        body.Write(name);

        byte[] bodyBytes = body.ToArray();
        string roomKey = DeriveRoomKey(_activeKey.Secret, claims.RoomCode, claims.ServerSessionId);
        byte[] mac = ComputeMac(roomKey, bodyBytes, claims.RoomCode, claims.ServerSessionId);
        return ToBase64Url([.. bodyBytes, .. mac]);
    }

    private static byte[] ComputeMac(string secret, byte[] body, string roomCode, string serverSessionId)
    {
        byte[] message = [.. body, 0, .. Encoding.UTF8.GetBytes(roomCode), 0, .. Encoding.UTF8.GetBytes(serverSessionId)];
        byte[] full = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), message);
        return full[..MacBytes];
    }

    private static byte[] TrimUtf8(string value, int maxBytes)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length <= maxBytes)
            return bytes;

        int length = maxBytes;
        while (length > 0 && (bytes[length] & 0xC0) == 0x80)
            length--;
        return bytes[..length];
    }

    private static string ToBase64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
