using MemoryPack;

namespace Network.Messages
{
    /// <summary>Dùng cho cả MessageTag.Login và MessageTag.Register.</summary>
    [MemoryPackable]
    public partial class AuthRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}
