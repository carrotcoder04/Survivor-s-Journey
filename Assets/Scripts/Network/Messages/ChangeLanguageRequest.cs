using Localizations;
using MemoryPack;

namespace Network.Messages
{
    [MemoryPackable]
    public partial class ChangeLanguageRequest
    {
        public LanguageType Language { get; set; }
    }
}
