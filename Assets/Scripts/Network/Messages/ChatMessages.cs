using MemoryPack;

namespace Network.Messages
{
    public enum ChatChannel : byte
    {
        /// <summary>Kênh chung ở sảnh: mọi người đang online đều thấy.</summary>
        World = 0,

        /// <summary>Tin riêng giữa hai người đã kết bạn.</summary>
        Private = 1,

        /// <summary>Kênh phòng: những người cùng phòng chờ / trận. ToName là mã phòng.</summary>
        Room = 2
    }

    /// <summary>MessageTag.ChatSend: gửi một tin. ToId chỉ dùng cho tin riêng. Thứ tự field phải khớp server.</summary>
    [MemoryPackable]
    public partial class ChatSendRequest
    {
        public ChatChannel Channel { get; set; }
        public int ToId { get; set; }
        public string Text { get; set; } = string.Empty;
    }

    /// <summary>Trả lời ChatSend. Tin đã gửi về qua MessageTag.ChatMessage như mọi tin khác.</summary>
    [MemoryPackable]
    public partial class ChatSendResult : Result
    {
    }

    /// <summary>Một tin chat backend đẩy xuống (MessageTag.ChatMessage).</summary>
    [MemoryPackable]
    public partial class ChatMessage
    {
        public long Id { get; set; }
        public ChatChannel Channel { get; set; }
        public int FromId { get; set; }
        public string FromName { get; set; } = string.Empty;
        public int ToId { get; set; }
        public string ToName { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;

        /// <summary>Unix milliseconds (UTC).</summary>
        public long SentAt { get; set; }
    }

    /// <summary>Trả lời MessageTag.ChatHistory: tin kênh chung gần đây và tin riêng của mình, cũ trước mới sau.</summary>
    [MemoryPackable]
    public partial class ChatHistoryResult
    {
        public ChatMessage[] Messages { get; set; } = System.Array.Empty<ChatMessage>();
    }
}
