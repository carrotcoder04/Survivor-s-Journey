namespace Network.Session
{
    /// <summary>Các trạng thái sau khi handshake xong; khớp với ClientStateId bên server.</summary>
    public enum ClientStateId
    {
        Auth,
        Character,
        Game,

        /// <summary>Kết nối của Dedicated Server, không phải người chơi.</summary>
        GameServer,
    }
}
