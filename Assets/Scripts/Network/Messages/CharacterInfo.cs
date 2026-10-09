using Data.Models;
using MemoryPack;

namespace Network.Messages
{
    /// <summary>Trả lời MessageTag.GetCharacter. Character null nếu tài khoản chưa có nhân vật.</summary>
    [MemoryPackable]
    public partial class CharacterInfo
    {
        public Character Character { get; set; }
    }
}
