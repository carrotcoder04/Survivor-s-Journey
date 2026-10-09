using MemoryPack;

namespace Network.Messages
{
    [MemoryPackable]
    public partial class CreateCharacterRequest
    {
        public string Name { get; set; } = string.Empty;
    }
}
