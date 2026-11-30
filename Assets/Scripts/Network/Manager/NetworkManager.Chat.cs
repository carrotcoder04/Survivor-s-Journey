using System;
using Network.Messages;

namespace Network
{
    /// <summary>
    /// Phần chat ở sảnh của NetworkManager: kênh chung và tin riêng với bạn bè. Event gọi trên main thread.
    /// Tin mình gửi cũng về qua <see cref="OnChatMessage"/> (backend gửi lại cho người gửi).
    /// </summary>
    public partial class NetworkManager
    {
        /// <summary>Một tin mới (kênh chung, hoặc tin riêng mình gửi / nhận).</summary>
        public event Action<ChatMessage> OnChatMessage;

        /// <summary>Tin gần đây, trả lời <see cref="RequestChatHistory"/>.</summary>
        public event Action<ChatMessage[]> OnChatHistory;

        /// <summary>Kết quả gửi tin; thất bại thì Messages có lý do (gửi quá nhanh, bạn offline...).</summary>
        public event Action<ChatSendResult> OnChatSendResult;

        public bool SendWorldChat(string text)
            => SendGame(MessageTag.ChatSend, new ChatSendRequest { Channel = ChatChannel.World, Text = text ?? string.Empty });

        public bool SendPrivateChat(int characterId, string text)
            => SendGame(MessageTag.ChatSend, new ChatSendRequest { Channel = ChatChannel.Private, ToId = characterId, Text = text ?? string.Empty });

        /// <summary>Gửi vào kênh của phòng mình đang ở (phòng chờ hoặc trận).</summary>
        public bool SendRoomChat(string text)
            => SendGame(MessageTag.ChatSend, new ChatSendRequest { Channel = ChatChannel.Room, Text = text ?? string.Empty });

        public bool RequestChatHistory() => SendGame(MessageTag.ChatHistory, new EmptyMessage());

        private void ResetChatEvents()
        {
            OnChatMessage = null;
            OnChatHistory = null;
            OnChatSendResult = null;
        }

        internal void RaiseChatMessage(ChatMessage message) => OnChatMessage?.Invoke(message);

        internal void RaiseChatHistory(ChatMessage[] messages) => OnChatHistory?.Invoke(messages);

        internal void RaiseChatSendResult(ChatSendResult result) => OnChatSendResult?.Invoke(result);
    }
}
