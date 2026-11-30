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
        /// <summary>Backend CharacterId, from the verified join ticket.</summary>
        public int CharacterId;
        /// <summary>Data.Models.CharacterClass of the character, from the verified join ticket.</summary>
        public byte CharacterClass;
        /// <summary>
        /// Match started and the player lost the connection: the slot (and the character) is kept for them to rejoin.
        /// <see cref="PlayerRef"/> is then the old, gone connection.
        /// </summary>
        public NetworkBool IsDisconnected;
    }
}
