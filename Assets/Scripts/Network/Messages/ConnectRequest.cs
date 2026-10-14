using Localizations;
using MemoryPack;

namespace Network.Messages
{
    /// <summary>Nội dung của message Connect: báo cho server ngôn ngữ và nền tảng đang dùng.</summary>
    [MemoryPackable]
    public partial class ConnectRequest
    {
        public LanguageType Language { get; set; }
        public Platform Platform { get; set; }

        /// <summary>Token phiên cũ khi kết nối lại; rỗng nếu là phiên mới.</summary>
        public string ResumeToken { get; set; } = string.Empty;
    }
}
