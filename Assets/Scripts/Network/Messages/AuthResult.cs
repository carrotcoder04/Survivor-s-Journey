using MemoryPack;

namespace Network.Messages
{
    /// <summary>Kết quả đăng nhập / đăng ký, server trả về cùng tag với request.</summary>
    [MemoryPackable]
    public partial class AuthResult : Result
    {
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
    }
}
