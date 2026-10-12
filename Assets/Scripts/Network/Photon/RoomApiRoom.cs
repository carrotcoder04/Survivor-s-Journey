using System;

namespace Network.Photon
{
    /// <summary>
    /// Matches the non-secret public room representation returned by the ASP.NET backend.
    /// </summary>
    [Serializable]
    public sealed class RoomApiRoom
    {
        public string roomCode;
        public string status;
        public string photonRegion;
        public int maxPlayers;
        public string failureReason;
        public string joinTicket;

        public bool IsReady => string.Equals(status, "Ready", StringComparison.OrdinalIgnoreCase);
    }
}
