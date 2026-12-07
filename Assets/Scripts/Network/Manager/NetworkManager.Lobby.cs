using System;
using Network.Messages;

namespace Network
{
    /// <summary>
    /// Phần map sảnh của NetworkManager: báo vị trí của mình và nhận vị trí người khác cùng kênh để thấy nhau.
    /// Event gọi trên main thread. Rớt mạng thì server cho mình rời sảnh; kết nối lại xong phải gọi <see cref="EnterLobby"/> lại.
    /// </summary>
    public partial class NetworkManager
    {
        /// <summary>Trả lời <see cref="EnterLobby"/>: danh sách đầy đủ những người khác trong kênh.</summary>
        public event Action<LobbySnapshot> OnLobbySnapshot;

        /// <summary>Thay đổi trong kênh từ nhịp trước (có thể có cả chính mình, bỏ qua theo Id).</summary>
        public event Action<LobbyUpdate> OnLobbyUpdate;

        public bool EnterLobby(float x, float y) => SendGame(MessageTag.LobbyEnter, new LobbyEnterRequest { X = x, Y = y });

        public bool SendLobbyMove(float x, float y, bool moving, bool flipX)
            => SendGame(MessageTag.LobbyMove, new LobbyMoveRequest { X = x, Y = y, Moving = moving, FlipX = flipX });

        public bool LeaveLobby() => SendGame(MessageTag.LobbyLeave, new EmptyMessage());

        private void ResetLobbyEvents()
        {
            OnLobbySnapshot = null;
            OnLobbyUpdate = null;
        }

        internal void RaiseLobbySnapshot(LobbySnapshot snapshot) => OnLobbySnapshot?.Invoke(snapshot);

        internal void RaiseLobbyUpdate(LobbyUpdate update) => OnLobbyUpdate?.Invoke(update);
    }
}
