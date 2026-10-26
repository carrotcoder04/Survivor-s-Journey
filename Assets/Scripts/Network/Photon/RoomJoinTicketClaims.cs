using System;

namespace Network.Photon
{
    /// <summary>
    /// Represents the signed room-admission claims validated by the dedicated server.
    /// userId is the backend CharacterId.
    /// </summary>
    [Serializable]
    public sealed class RoomJoinTicketClaims
    {
        public int version;
        public string roomCode;
        public string matchId;
        public string userId;
        public string displayName;
        public byte characterClass;
        public string nonce;
        public long expiresAtUnixSeconds;
    }
}
