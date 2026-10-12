using System;

namespace Network.Photon
{
    /// <summary>
    /// Represents the signed room-admission claims validated by the dedicated server.
    /// </summary>
    [Serializable]
    public sealed class RoomJoinTicketClaims
    {
        public int version;
        public string keyId;
        public string roomCode;
        public string serverSessionId;
        public string userId;
        public string displayName;
        public string nonce;
        public long issuedAtUnixSeconds;
        public long expiresAtUnixSeconds;
    }
}
