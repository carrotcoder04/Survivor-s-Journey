using MemoryPack;

namespace Network.Messages
{
    // Khớp SurvivalsJourneyServer.Network.Messages.WarehouseMessages, cùng thứ tự field.

    /// <summary>Trả lời MessageTag.GetWarehouse: số ô kho hiện tại, giới hạn và giá mở rộng tiếp theo.</summary>
    [MemoryPackable]
    public partial class WarehouseInfo
    {
        public int Slots { get; set; }
        public int MaxSlots { get; set; }
        public int SlotsPerExpand { get; set; }

        /// <summary>Giá (Gem) cho lần mở rộng tiếp theo, 0 khi đã tối đa.</summary>
        public long NextExpandCost { get; set; }
    }

    /// <summary>Trả lời MessageTag.ExpandWarehouse: tiền mới (Gem) và thông tin kho sau khi mở rộng.</summary>
    [MemoryPackable]
    public partial class ExpandWarehouseResult : InventoryResult
    {
        public WarehouseInfo Warehouse { get; set; } = new WarehouseInfo();
    }
}
