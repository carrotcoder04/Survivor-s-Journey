using Network.Handshake;
using Network.Session.Handlers;
using Network.Session.States;

namespace Network.Session
{
    /// <summary>
    /// Kết nối đã qua Connect. Message được xử lý bởi state hiện tại
    /// và các handler dùng chung cho mọi state.
    /// </summary>
    public class Client : ClientConnection
    {
        private readonly CoreMessageHandler<MessageTag> coreModule = new CoreMessageHandler<MessageTag>();

        private readonly MessageStateHandler<MessageTag, ClientStateId> stateModule =
            new MessageStateHandler<MessageTag, ClientStateId>();

        public NetworkManager Manager { get; }
        public IClientState State => stateModule.State as IClientState;

        public Client(HandshakeClient handshake)
        {
            Manager = handshake.Manager;
            AddModule(coreModule);
            AddModule(stateModule);
            AddHandler(new LanguageHandler(this, handshake.Language));
            AddHandler(new HeartbeatHandler(this));
            ChangeState(new AuthState(this));
            Attach(handshake);
        }

        /// <summary>
        /// Nhận socket từ HandshakeClient; từ đây message đi vào Client này.
        /// Khi kết nối lại thành công, socket mới được gắn vào Client cũ nên state và handler giữ nguyên.
        /// </summary>
        internal Client Attach(HandshakeClient handshake)
        {
            var previous = Connection;
            var connection = handshake.Connection;
            Connection = connection;
            handshake.TransferProtocol(connection, this);
            if (previous != null && previous != connection)
            {
                RemoveProtocol(previous);
            }

            return this;
        }

        public void AddHandler(IClientHandler handler)
        {
            coreModule.AddHandler(handler);
        }

        public void RemoveHandler<T>() where T : IClientHandler
        {
            coreModule.RemoveHandler<T>();
        }

        public T GetHandler<T>() where T : IClientHandler
        {
            return coreModule.GetHandler<T>();
        }

        public void ChangeState(IClientState state)
        {
            stateModule.ChangeState(state);
        }

        protected override void OnDisconnected(IProtocol<MessageTag> protocol)
        {
            // Socket cũ đã được thay bằng socket mới thì bỏ qua.
            if (protocol != Connection)
            {
                return;
            }

            Manager.ClientDisconnected(this);
        }
    }
}
