using Fusion;

namespace Network.Photon
{
    /// <summary>
    /// Networked data for one fixed lobby slot.
    /// The NetworkArray index is the slot index.
    /// </summary>
    public struct LobbyPlayerData : INetworkStruct
    {
        public PlayerRef PlayerRef;
        public NetworkBool IsOccupied;
        public NetworkBool IsReady;
        public NetworkString<_32> NickName;
        public int CharacterId;
    }
}
