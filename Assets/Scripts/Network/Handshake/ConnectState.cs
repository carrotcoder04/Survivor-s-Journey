using Network.Extensions.MemoryPack;
using Network.Messages;

namespace Network.Handshake
{
    /// <summary>Bước duy nhất của handshake: gửi Connect, nhận ConnectResult (kèm token phiên). Không kiểm tra version.</summary>
    internal class ConnectState : IMessageState<MessageTag, HandshakeState>
    {
        private readonly HandshakeClient client;

        public ConnectState(HandshakeClient client)
        {
            this.client = client;
        }

        public HandshakeState State => HandshakeState.Connect;

        public void OnEnter()
        {
            var request = new ConnectRequest
            {
                Language = client.Language,
                Platform = PlatformUtils.Current,
                ResumeToken = client.ResumeToken ?? string.Empty,
            };
            client.Connection.MemSend(MessageTag.Connect, request);
        }

        public void Handle(Message<MessageTag> message)
        {
            if (message.Tag != MessageTag.ConnectResult)
            {
                return;
            }

            var result = message.Reader.MemRead<ConnectResult>() ?? new ConnectResult();
            client.Manager.HandshakeConnectResult(client, result);
        }

        public void OnLeave()
        {
        }
    }
}
