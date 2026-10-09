using Network.Extensions.MemoryPack;
using Network.Messages;

namespace Network.Session.Handlers
{
    /// <summary>Nhận Ping server trả về và báo cho NetworkManager (trên main thread).</summary>
    public class HeartbeatHandler : IClientHandler
    {
        private static readonly MessageTag[] Tags = { MessageTag.Ping };

        private readonly Client client;

        public HeartbeatHandler(Client client)
        {
            this.client = client;
        }

        public MessageTag[] HandleTag => Tags;

        public void OnEnter()
        {
        }

        public void Handle(Message<MessageTag> message)
        {
            var ping = message.Reader.MemRead<PingMessage>();
            var manager = client.Manager;
            var sentAt = ping?.Time ?? 0;
            manager.Invoke(() => manager.HandlePong(sentAt));
        }

        public void OnLeave()
        {
        }

        public void OnDisconnect(IProtocol<MessageTag> protocol)
        {
        }
    }
}
