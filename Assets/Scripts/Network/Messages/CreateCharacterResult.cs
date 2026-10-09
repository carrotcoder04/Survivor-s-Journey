using Data.Models;
using MemoryPack;

namespace Network.Messages
{
    [MemoryPackable]
    public partial class CreateCharacterResult : Result
    {
        public Character Character { get; set; }
    }
}
