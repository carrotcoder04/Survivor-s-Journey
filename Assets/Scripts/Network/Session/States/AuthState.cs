using Network.Extensions.MemoryPack;
using Network.Messages;

namespace Network.Session.States
{
    /// <summary>
    /// State đầu tiên sau handshake: đăng nhập hoặc đăng ký (đăng ký xong là đăng nhập luôn).
    /// Gọi qua <see cref="NetworkManager.Login"/> / <see cref="NetworkManager.Register"/>, kết quả báo qua
    /// NetworkManager.OnAuthResult. Thành công thì chuyển sang <see cref="CharacterState"/>.
    /// Lưu ý Handle chạy trên thread đọc socket, đụng tới Unity thì bọc trong client.Manager.Invoke(...).
    /// </summary>
    public class AuthState : IClientState
    {
        private readonly Client client;

        public AuthState(Client client)
        {
            this.client = client;
        }

        public ClientStateId State => ClientStateId.Auth;

        /// <summary>Đang chờ server trả lời, không gửi thêm request.</summary>
        public bool IsBusy { get; private set; }

        public void OnEnter()
        {
        }

        public bool Login(string username, string password) => Send(MessageTag.Login, username, password);

        public bool Register(string username, string password) => Send(MessageTag.Register, username, password);

        private bool Send(MessageTag tag, string username, string password)
        {
            if (IsBusy || !client.IsConnected)
            {
                return false;
            }

            IsBusy = true;
            client.MemSend(tag, new AuthRequest
            {
                Username = username?.Trim() ?? string.Empty,
                Password = password ?? string.Empty,
            });
            return true;
        }

        public void Handle(Message<MessageTag> message)
        {
            if (message.Tag != MessageTag.Login && message.Tag != MessageTag.Register)
            {
                return;
            }

            var result = message.Reader.MemRead<AuthResult>() ?? new AuthResult();
            if (result.Success)
            {
                // Đổi state ngay trên thread đọc: message của CharacterState có thể đến ngay sau.
                client.ChangeState(new CharacterState(client));
            }

            var manager = client.Manager;
            manager.Invoke(() =>
            {
                IsBusy = false;
                manager.RaiseAuthResult(result);
            });
        }

        public void OnLeave()
        {
            IsBusy = false;
        }
    }
}
