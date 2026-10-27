using Data.Models;
using MemoryPack;

namespace Network.Messages
{
    // Khớp SurvivalsJourneyServer.Network.Messages.FusionMessages, cùng thứ tự field.

    /// <summary>Luật ghép của một bậc: Count món độ hiếm From ra một món độ hiếm From + 1.</summary>
    [MemoryPackable]
    public partial class FusionTierInfo
    {
        public ItemRarity From { get; set; }
        public int Count { get; set; }
        public CurrencyType Currency { get; set; }
        public long Cost { get; set; }
        public float SuccessRate { get; set; }
    }

    [MemoryPackable]
    public partial class FusionRulesInfo
    {
        public FusionTierInfo[] Tiers { get; set; } = System.Array.Empty<FusionTierInfo>();
    }

    [MemoryPackable]
    public partial class FuseRequest
    {
        public uint[] ItemIds { get; set; } = System.Array.Empty<uint>();
    }

    /// <summary>Success: request hợp lệ (đã trừ tiền). Fused: ghép thành công, nhận ResultTemplateId.</summary>
    [MemoryPackable]
    public partial class FuseResult : InventoryResult
    {
        public bool Fused { get; set; }
        public ushort ResultTemplateId { get; set; }
    }
}
