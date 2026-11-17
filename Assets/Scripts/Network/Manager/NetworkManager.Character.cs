using System;
using Data.Models;
using Network.Messages;
using Network.Session.States;
using CharacterInfo = Network.Messages.CharacterInfo;

namespace Network
{
    /// <summary>
    /// Phần nhân vật của NetworkManager: lấy / tạo nhân vật rồi "vào game" (sẵn sàng làm việc với dữ liệu bền).
    /// Vào trận thì client tự dùng Photon Fusion. Mọi event được gọi trên main thread.
    /// </summary>
    public partial class NetworkManager
    {
        /// <summary>Kết quả GetCharacter. Character null nghĩa là tài khoản chưa có nhân vật.</summary>
        public event Action<CharacterInfo> OnCharacterInfo;
        public event Action<CreateCharacterResult> OnCreateCharacterResult;
        public event Action<Result> OnEnterGameResult;

        public Character MyCharacter { get; private set; }

        /// <summary>Đã vào game (Client đang ở GameState).</summary>
        public bool InGame { get; private set; }

        /// <summary>Lấy nhân vật của tài khoản, kết quả qua <see cref="OnCharacterInfo"/>.</summary>
        public bool GetCharacter()
        {
            return IsReady && Client.State is CharacterState state && state.GetCharacter();
        }

        public bool CreateCharacter(string name, CharacterClass characterClass)
        {
            return IsReady && Client.State is CharacterState state && state.CreateCharacter(name, characterClass);
        }

        public bool EnterGame()
        {
            return IsReady && Client.State is CharacterState state && state.EnterGame();
        }

        private void ResetCharacterState(bool clearEvents)
        {
            MyCharacter = null;
            InGame = false;
            if (!clearEvents)
            {
                return;
            }

            OnCharacterInfo = null;
            OnCreateCharacterResult = null;
            OnEnterGameResult = null;
        }

        internal void RaiseCharacterInfo(CharacterInfo info)
        {
            MyCharacter = info.Character;
            OnCharacterInfo?.Invoke(info);
        }

        internal void RaiseCreateCharacterResult(CreateCharacterResult result)
        {
            if (result.Success && result.Character != null)
            {
                MyCharacter = result.Character;
            }

            OnCreateCharacterResult?.Invoke(result);
        }

        internal void RaiseEnterGameResult(Result result)
        {
            InGame = result.Success;
            OnEnterGameResult?.Invoke(result);
        }
    }
}
