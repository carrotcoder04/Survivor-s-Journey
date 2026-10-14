using MemoryPack;

namespace Network.Messages
{
    /// <summary>Request không cần dữ liệu (GetCharacter, EnterGame): chỉ tag là đủ.</summary>
    [MemoryPackable]
    public partial class EmptyMessage
    {
    }
}
