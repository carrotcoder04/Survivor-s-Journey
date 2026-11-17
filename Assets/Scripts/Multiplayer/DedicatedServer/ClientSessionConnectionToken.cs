using System;
using System.Text;

namespace Network.Photon
{
    /// <summary>
    /// Serializes a backend-issued room ticket into Fusion's connection token.
    /// </summary>
    public static class ClientSessionConnectionToken
    {
        /// <summary>Fusion truncates connection tokens above this size.</summary>
        public const int MaxTokenBytes = 128;

        public static byte[] Create(string joinTicket)
        {
            return Encoding.UTF8.GetBytes(joinTicket ?? string.Empty);
        }

        public static bool TryRead(byte[] token, out string joinTicket)
        {
            joinTicket = string.Empty;
            if (token == null || token.Length == 0 || token.Length > MaxTokenBytes)
                return false;

            joinTicket = Encoding.UTF8.GetString(token).TrimEnd('\0');
            return !string.IsNullOrWhiteSpace(joinTicket);
        }
    }
}
