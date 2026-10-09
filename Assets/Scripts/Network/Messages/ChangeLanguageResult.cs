using Localizations;
using MemoryPack;

namespace Network.Messages
{
    [MemoryPackable]
    public partial class ChangeLanguageResult : Result
    {
        /// <summary>Ngôn ngữ server đang dùng cho client sau request này.</summary>
        public LanguageType Language { get; set; }
    }
}
