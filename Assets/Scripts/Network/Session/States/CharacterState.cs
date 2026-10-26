using Data.Models;
using Network.Extensions.MemoryPack;
using Network.Messages;

namespace Network.Session.States
{
    /// <summary>
    /// Sau khi đăng nhập: lấy nhân vật (mỗi tài khoản một nhân vật), tạo nếu chưa có, rồi vào game.
    /// Gọi qua NetworkManager.GetCharacter / CreateCharacter / EnterGame, kết quả báo qua event của NetworkManager.
    /// Vào game thành công thì chuyển sang <see cref="GameState"/>.
    /// </summary>
    public class CharacterState : IClientState
    {
        private readonly Client client;

        public CharacterState(Client client)
        {
            this.client = client;
        }

        public ClientStateId State => ClientStateId.Character;

        /// <summary>Đang chờ server trả lời, không gửi thêm request.</summary>
        public bool IsBusy { get; private set; }

        public void OnEnter()
        {
        }

        public bool GetCharacter()
        {
            if (!CanSend())
            {
                return false;
            }

            client.MemSend(MessageTag.GetCharacter, new EmptyMessage());
            return true;
        }

        public bool CreateCharacter(string name, CharacterClass characterClass)
        {
            if (!CanSend())
            {
                return false;
            }

            client.MemSend(MessageTag.CreateCharacter, new CreateCharacterRequest
            {
                Name = name?.Trim() ?? string.Empty,
                Class = characterClass,
            });
            return true;
        }

        public bool EnterGame()
        {
            if (!CanSend())
            {
                return false;
            }

            client.MemSend(MessageTag.EnterGame, new EmptyMessage());
            return true;
        }

        private bool CanSend()
        {
            if (IsBusy || !client.IsConnected)
            {
                return false;
            }

            IsBusy = true;
            return true;
        }

        public void Handle(Message<MessageTag> message)
        {
            var manager = client.Manager;
            switch (message.Tag)
            {
                case MessageTag.GetCharacter:
                {
                    var info = message.Reader.MemRead<CharacterInfo>() ?? new CharacterInfo();
                    manager.Invoke(() =>
                    {
                        IsBusy = false;
                        manager.RaiseCharacterInfo(info);
                    });
                    break;
                }
                case MessageTag.CreateCharacter:
                {
                    var result = message.Reader.MemRead<CreateCharacterResult>() ?? new CreateCharacterResult();
                    manager.Invoke(() =>
                    {
                        IsBusy = false;
                        manager.RaiseCreateCharacterResult(result);
                    });
                    break;
                }
                case MessageTag.EnterGame:
                {
                    var result = message.Reader.MemRead<Result>() ?? new Result();
                    if (result.Success)
                    {
                        // Đổi state ngay trên thread đọc: message của GameState có thể đến ngay sau.
                        client.ChangeState(new GameState(client));
                    }

                    manager.Invoke(() =>
                    {
                        IsBusy = false;
                        manager.RaiseEnterGameResult(result);
                    });
                    break;
                }
            }
        }

        public void OnLeave()
        {
        }
    }
}
