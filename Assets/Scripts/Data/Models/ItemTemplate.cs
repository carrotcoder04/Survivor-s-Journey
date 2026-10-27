using MemoryPack;

namespace Data.Models
{
    /// <summary>Khớp SurvivalsJourneyServer.Data.Models.ItemTemplate (cùng thứ tự field).</summary>
    [MemoryPackable]
    public partial class ItemTemplate
    {
        public ushort Id { get; set; }
        public string Name { get; set; }
        public ItemType Type { get; set; }
        public int MaxStack { get; set; }
        public ItemRarity Rarity { get; set; }
        public int RequiredLevel { get; set; }
        public byte AllowedClasses { get; set; }
        public long SellPrice { get; set; }
        public ItemBaseData BaseData { get; set; }
    }
}
