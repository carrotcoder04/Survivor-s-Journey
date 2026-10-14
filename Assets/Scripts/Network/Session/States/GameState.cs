namespace Network.Session.States
{
    /// <summary>
    /// Đã chọn nhân vật: dùng cho các request về dữ liệu bền (profile, kho đồ, kết quả trận...).
    /// Gameplay trong trận do Photon Fusion lo, không đi qua kết nối này.
    /// Thêm request mới: thêm tag trong <see cref="MessageTag"/> (khớp server) rồi xử lý trong <see cref="Handle"/>.
    /// </summary>
    public class GameState : IClientState
    {
        private readonly Client client;

        public GameState(Client client)
        {
            this.client = client;
        }

        public ClientStateId State => ClientStateId.Game;

        public Client Client => client;

        public void OnEnter()
        {
        }

        public void Handle(Message<MessageTag> message)
        {
        }

        public void OnLeave()
        {
        }
    }
}
