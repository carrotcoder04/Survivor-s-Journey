using Localizations;
using Network.Extensions.MemoryPack;
using Network.Messages;

namespace Network.Session.Handlers
{
    /// <summary>
    /// Báo cho server khi người chơi đổi ngôn ngữ giữa phiên, để các câu server trả về
    /// (Result.Messages) theo đúng ngôn ngữ đang hiển thị.
    /// </summary>
    public class LanguageHandler : IClientHandler
    {
        private static readonly MessageTag[] Tags = { MessageTag.ChangeLanguage };

        private readonly Client client;
        private LanguageType requested;

        public LanguageHandler(Client client, LanguageType current)
        {
            this.client = client;
            requested = current;
        }

        public MessageTag[] HandleTag => Tags;

        public void Sync(LanguageType type)
        {
            if (requested == type)
            {
                return;
            }

            requested = type;
            client.MemSend(MessageTag.ChangeLanguage, new ChangeLanguageRequest { Language = type });
        }

        public void OnEnter()
        {
        }

        public void Handle(Message<MessageTag> message)
        {
            var result = message.Reader.MemRead<ChangeLanguageResult>();
            var manager = client.Manager;
            manager.Invoke(() => manager.RaiseChangeLanguageResult(result));
        }

        public void OnLeave()
        {
        }

        public void OnDisconnect(IProtocol<MessageTag> protocol)
        {
        }
    }
}