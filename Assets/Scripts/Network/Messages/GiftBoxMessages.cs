using MemoryPack;

namespace Network.Messages
{
    // Khớp SurvivalsJourneyServer.Network.Messages.GiftBoxMessages, cùng thứ tự field.

    /// <summary>MessageTag.OpenGiftBox: mở Count rương của chồng ItemId trong túi. Trả lời bằng <see cref="OpenGiftBoxResult"/>.</summary>
    [MemoryPackable]
    public partial class OpenGiftBoxRequest
    {
        public uint ItemId { get; set; }
        public int Count { get; set; } = 1;
    }

    /// <summary>Một loại item nhận được và số lượng.</summary>
    [MemoryPackable]
    public partial class RewardItem
    {
        public ushort TemplateId { get; set; }
        public int Quantity { get; set; }
    }

    /// <summary>Kết quả mở rương: Opened rương loại BoxTemplateId, nhận RewardGold vàng và Rewards (đã vào túi).</summary>
    [MemoryPackable]
    public partial class OpenGiftBoxResult : InventoryResult
    {
        public ushort BoxTemplateId { get; set; }
        public int Opened { get; set; }
        public long RewardGold { get; set; }
        public RewardItem[] Rewards { get; set; } = System.Array.Empty<RewardItem>();
    }
}
