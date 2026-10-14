using System;

namespace Network.Photon
{
    /// <summary>
    /// Represents the backend-owned metadata delivered to one allocated dedicated-server process.
    /// Every secret here is scoped to this room/session only.
    /// </summary>
    [Serializable]
    public sealed class DedicatedServerSessionMetadata
    {
        public string roomCode;
        public string photonRegion;
        public string serverId;
        public string serverSessionId;
        public string backendBaseUrl;
        public string serverCallbackCredential;
        public DedicatedServerTicketSigningKey[] joinTicketSigningKeys;
        public int maxPlayers;
        public int emptyRoomTimeoutSeconds;
        public int joinTicketLifetimeSeconds;

        public bool IsValid(out string error)
        {
            if (!IsRoomCode(roomCode))
            {
                error = "RoomCode must contain exactly six digits.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(photonRegion)
                || string.IsNullOrWhiteSpace(serverId)
                || string.IsNullOrWhiteSpace(serverSessionId)
                || string.IsNullOrWhiteSpace(backendBaseUrl)
                || string.IsNullOrWhiteSpace(serverCallbackCredential)
                || joinTicketSigningKeys == null
                || joinTicketSigningKeys.Length == 0)
            {
                error = "Dedicated server allocation metadata is incomplete.";
                return false;
            }

            if (!Uri.TryCreate(backendBaseUrl, UriKind.Absolute, out _))
            {
                error = "BackendBaseUrl must be an absolute URL.";
                return false;
            }

            for (int index = 0; index < joinTicketSigningKeys.Length; index++)
            {
                if (joinTicketSigningKeys[index] == null || !joinTicketSigningKeys[index].IsValid())
                {
                    error = "Dedicated server ticket keys are invalid.";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }

        private static bool IsRoomCode(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length != 6)
                return false;

            foreach (char character in value)
            {
                if (character < '0' || character > '9')
                    return false;
            }

            return true;
        }
    }
}
