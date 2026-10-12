using System;

namespace Network.Photon
{
    /// <summary>
    /// Holds one backend-issued ticket key for the lifetime of an allocated server process.
    /// </summary>
    [Serializable]
    public sealed class DedicatedServerTicketSigningKey
    {
        public string keyId;
        public string secret;

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(keyId) && !string.IsNullOrWhiteSpace(secret);
        }
    }
}
