using Data.Models;
using MemoryPack;

namespace Network.Messages
{
    // Khớp SurvivalsJourneyServer.Network.Messages (InventoryRequests, InventoryResult, CombatStatsInfo), cùng thứ tự field.

    /// <summary>MessageTag.MoveItem: chuyển item trong túi/kho sang ô khác (gộp nếu cùng loại, đổi chỗ nếu khác loại).</summary>
    [MemoryPackable]
    public partial class MoveItemRequest
    {
        public uint ItemId { get; set; }
        public ContainerType Container { get; set; }
        public ushort Slot { get; set; }
    }

    /// <summary>MessageTag.SplitItem: tách Quantity từ một chồng sang ô trống.</summary>
    [MemoryPackable]
    public partial class SplitItemRequest
    {
        public uint ItemId { get; set; }
        public int Quantity { get; set; }
        public ContainerType Container { get; set; }
        public ushort Slot { get; set; }
    }

    [MemoryPackable]
    public partial class DiscardItemRequest
    {
        public uint ItemId { get; set; }
        public int Quantity { get; set; }
    }

    [MemoryPackable]
    public partial class EquipItemRequest
    {
        public uint ItemId { get; set; }
    }

    [MemoryPackable]
    public partial class UnequipItemRequest
    {
        public EquipSlot Slot { get; set; }
    }

    /// <summary>
    /// Trả lời các request túi đồ (cùng tag với request). Chỉ gồm phần đã đổi:
    /// thay item theo Id trong <see cref="Items"/> và xóa các Id trong <see cref="Removed"/>.
    /// </summary>
    [MemoryPackable]
    public partial class InventoryResult : Result
    {
        public Item[] Items { get; set; } = System.Array.Empty<Item>();
        public uint[] Removed { get; set; } = System.Array.Empty<uint>();
        public long Gold { get; set; }

        /// <summary>Chỉ số chiến đấu mới khi đồ đang mặc thay đổi, null nếu không đổi.</summary>
        public CharacterStats CombatStats { get; set; }

        public long Gem { get; set; }
    }

    /// <summary>Trả lời MessageTag.GetCombatStats: chỉ số gốc cộng trang bị.</summary>
    [MemoryPackable]
    public partial class CombatStatsInfo
    {
        public CharacterStats Stats { get; set; } = new CharacterStats();
    }
}
