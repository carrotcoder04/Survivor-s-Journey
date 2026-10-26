using MemoryPack;

namespace Network.Messages
{
    /// <summary>Báo server app sắp vào nền, để server giữ phiên lâu hơn khi mất kết nối.</summary>
    [MemoryPackable]
    public partial class PauseMessage
    {
    }
}
