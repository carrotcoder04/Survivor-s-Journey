using Data.Models;
using MemoryPack;

namespace Network.Messages
{
    [MemoryPackable]
    public partial class CreateCharacterRequest
    {
        public string Name { get; set; } = string.Empty;
        public CharacterClass Class { get; set; }
    }
}
