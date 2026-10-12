using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Verifies HMAC room admission tickets before the dedicated Fusion server accepts a client connection.
    /// </summary>
    public static class ServerConnectionTicketValidator
    {
        private const byte TicketVersion = 2;
        private const int MacBytes = 16;

        public static bool TryValidate(
            byte[] connectionToken,
            string expectedRoomCode,
            string expectedServerSessionId,
            IReadOnlyList<DedicatedServerTicketSigningKey> signingKeys,
            int maximumLifetimeSeconds,
            out RoomJoinTicketClaims claims)
        {
            claims = null;
            if (string.IsNullOrWhiteSpace(expectedRoomCode)
                || string.IsNullOrWhiteSpace(expectedServerSessionId)
                || signingKeys == null
                || signingKeys.Count == 0)
                return false;

            if (!ClientSessionConnectionToken.TryRead(connectionToken, out string joinTicket)
                || !TryParseTicket(
                    joinTicket,
                    expectedRoomCode,
                    expectedServerSessionId,
                    signingKeys,
                    maximumLifetimeSeconds,
                    out RoomJoinTicketClaims parsedClaims))
            {
                return false;
            }

            claims = parsedClaims;
            return true;
        }

        /// <summary>
        /// Layout: version(1) keyIndex(1) expires(4, BE) nonce(8) userLen(1) user nameLen(1) name mac(16).
        /// Room code and server session are not transmitted; they are mixed into the MAC.
        /// </summary>
        private static bool TryParseTicket(
            string ticket,
            string roomCode,
            string serverSessionId,
            IReadOnlyList<DedicatedServerTicketSigningKey> signingKeys,
            int maximumLifetimeSeconds,
            out RoomJoinTicketClaims claims)
        {
            claims = null;
            byte[] data;
            try
            {
                data = FromBase64Url(ticket);
            }
            catch (FormatException)
            {
                return false;
            }

            const int headerBytes = 14;
            if (data.Length < headerBytes + 2 + MacBytes || data[0] != TicketVersion)
                return false;

            int keyIndex = data[1];
            if (keyIndex >= signingKeys.Count)
                return false;

            DedicatedServerTicketSigningKey signingKey = signingKeys[keyIndex];
            if (signingKey == null || !signingKey.IsValid())
                return false;

            int bodyLength = data.Length - MacBytes;
            int cursor = headerBytes;
            int userLength = data[cursor++];
            if (userLength == 0 || cursor + userLength + 1 > bodyLength)
                return false;
            string userId = Encoding.UTF8.GetString(data, cursor, userLength);
            cursor += userLength;

            int nameLength = data[cursor++];
            if (cursor + nameLength != bodyLength)
                return false;
            string displayName = nameLength > 0 ? Encoding.UTF8.GetString(data, cursor, nameLength) : "Player";

            byte[] body = new byte[bodyLength];
            Buffer.BlockCopy(data, 0, body, 0, bodyLength);
            byte[] message = Concat(body, new byte[] { 0 }, Encoding.UTF8.GetBytes(roomCode),
                new byte[] { 0 }, Encoding.UTF8.GetBytes(serverSessionId));
            byte[] expectedMac = new byte[MacBytes];
            using (HMACSHA256 hmac = new HMACSHA256(Encoding.UTF8.GetBytes(signingKey.secret)))
                Buffer.BlockCopy(hmac.ComputeHash(message), 0, expectedMac, 0, MacBytes);

            byte[] providedMac = new byte[MacBytes];
            Buffer.BlockCopy(data, bodyLength, providedMac, 0, MacBytes);
            if (!CryptographicOperations.FixedTimeEquals(expectedMac, providedMac))
                return false;

            long expires = ((long)data[2] << 24) | ((long)data[3] << 16) | ((long)data[4] << 8) | data[5];
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long maximumLifetime = Math.Max(30, maximumLifetimeSeconds) + 30L;
            if (expires < now || expires - now > maximumLifetime)
                return false;

            claims = new RoomJoinTicketClaims
            {
                version = TicketVersion,
                keyId = signingKey.keyId,
                roomCode = roomCode,
                serverSessionId = serverSessionId,
                userId = userId,
                displayName = displayName,
                nonce = BitConverter.ToString(data, 6, 8).Replace("-", string.Empty),
                expiresAtUnixSeconds = expires
            };
            return true;
        }

        private static byte[] Concat(params byte[][] parts)
        {
            int total = 0;
            foreach (byte[] part in parts)
                total += part.Length;

            byte[] result = new byte[total];
            int offset = 0;
            foreach (byte[] part in parts)
            {
                Buffer.BlockCopy(part, 0, result, offset, part.Length);
                offset += part.Length;
            }

            return result;
        }

        private static DedicatedServerTicketSigningKey FindSigningKey(
            IReadOnlyList<DedicatedServerTicketSigningKey> signingKeys,
            string keyId)
        {
            for (int index = 0; index < signingKeys.Count; index++)
            {
                DedicatedServerTicketSigningKey key = signingKeys[index];
                if (key != null
                    && key.IsValid()
                    && string.Equals(key.keyId, keyId, StringComparison.Ordinal))
                {
                    return key;
                }
            }

            return null;
        }

        private static byte[] FromBase64Url(string value)
        {
            string base64 = value.Replace('-', '+').Replace('_', '/');
            int padding = (4 - (base64.Length % 4)) % 4;
            return Convert.FromBase64String(base64.PadRight(base64.Length + padding, '='));
        }
    }
}
