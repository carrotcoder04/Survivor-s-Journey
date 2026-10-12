using System;
using System.Security.Cryptography;
using System.Text;

namespace Network.Photon
{
    /// <summary>
    /// Validates the backend-issued HMAC ticket before a server starts Fusion.
    /// </summary>
    public static class DedicatedServerTicketValidator
    {
        public static bool IsValid(DedicatedServerSessionMetadata metadata, out string error)
        {
            error = string.Empty;
            if (metadata == null)
            {
                error = "Server metadata is missing.";
                return false;
            }

            string[] parts = metadata.serverTicket.Split('.');
            if (parts.Length != 2)
            {
                error = "Server ticket format is invalid.";
                return false;
            }

            try
            {
                byte[] payload = FromBase64Url(parts[0]);
                byte[] signature = FromBase64Url(parts[1]);
                byte[] secret = Encoding.UTF8.GetBytes(metadata.serverTicketSecret);
                byte[] expected;
                using (HMACSHA256 hmac = new HMACSHA256(secret))
                    expected = hmac.ComputeHash(payload);
                if (signature.Length != expected.Length || !CryptographicOperations.FixedTimeEquals(signature, expected))
                {
                    error = "Server ticket signature is invalid.";
                    return false;
                }

                string[] values = Encoding.UTF8.GetString(payload).Split('|');
                if (values.Length != 5
                    || !long.TryParse(values[3], out long issuedAt)
                    || !long.TryParse(values[4], out long expiresAt)
                    || !string.Equals(values[0], metadata.serverId, StringComparison.Ordinal)
                    || !string.Equals(values[1], metadata.roomCode, StringComparison.Ordinal)
                    || !string.Equals(values[2], metadata.serverSessionId, StringComparison.Ordinal))
                {
                    error = "Server ticket claims do not match launch metadata.";
                    return false;
                }

                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (issuedAt > now + 30 || expiresAt <= now)
                {
                    error = "Server ticket has expired or is not active.";
                    return false;
                }

                return true;
            }
            catch (FormatException)
            {
                error = "Server ticket encoding is invalid.";
                return false;
            }
        }

        private static byte[] FromBase64Url(string value)
        {
            string base64 = value.Replace('-', '+').Replace('_', '/');
            int padding = (4 - base64.Length % 4) % 4;
            return Convert.FromBase64String(base64.PadRight(base64.Length + padding, '='));
        }
    }
}
