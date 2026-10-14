using MemoryPack;

namespace Network.Messages
{
    /// <summary>Gửi định kỳ để giữ phiên; server trả lại nguyên nội dung để đo độ trễ.</summary>
    [MemoryPackable]
    public partial class PingMessage
    {
        /// <summary>Thời điểm gửi (ms, theo đồng hồ của client).</summary>
        public long Time { get; set; }
    }
}
