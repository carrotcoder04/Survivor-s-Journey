using MemoryPack;

namespace Network.Messages
{
    [MemoryPackable]
    public partial class ConnectResult : Result
    {
        public int Id { get; set; }
        public string Key { get; set; } = string.Empty;

        /// <summary>true nếu server đã gắn kết nối này vào phiên cũ theo ResumeToken.</summary>
        public bool Resumed { get; set; }

        /// <summary>Token để kết nối lại lần sau. Đổi mới sau mỗi lần kết nối.</summary>
        public string SessionToken { get; set; } = string.Empty;
    }
}
