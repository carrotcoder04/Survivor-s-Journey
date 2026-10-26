using Localizations;
using NativeTcp = System.Net.Sockets.TcpClient;

namespace Network.Handshake
{
    /// <summary>
    /// Kết nối vừa mở socket: gửi Connect (kèm ngôn ngữ, nền tảng, token phiên cũ).
    /// Server chấp nhận thì NetworkManager chuyển socket sang Session.Client.
    /// </summary>
    public class HandshakeClient : ClientConnection
    {
        private readonly MessageStateHandler<MessageTag, HandshakeState> stateModule =
            new MessageStateHandler<MessageTag, HandshakeState>();

        public NetworkManager Manager { get; }

        /// <summary>Ngôn ngữ đã gửi cho server trong Connect.</summary>
        public LanguageType Language { get; }

        /// <summary>Phiên cũ đang chờ kết nối lại; null nếu là phiên mới.</summary>
        public Session.Client ResumeClient { get; }

        public string ResumeToken { get; }

        public HandshakeClient(NativeTcp socket, NetworkManager manager, LanguageType language,
            Session.Client resumeClient = null, string resumeToken = null)
        {
            Manager = manager;
            Language = language;
            ResumeClient = resumeClient;
            ResumeToken = resumeToken;
            Connection = new TcpConnection(socket);
            AddProtocol(Connection);
            AddModule(stateModule);
            Connection.StartRead();
            stateModule.ChangeState(new ConnectState(this));
        }

        internal void ChangeState(IMessageState<MessageTag, HandshakeState> state)
        {
            stateModule.ChangeState(state);
        }

        protected override void OnDisconnected(IProtocol<MessageTag> protocol)
        {
            Manager.HandshakeDisconnected(this);
        }
    }
}
