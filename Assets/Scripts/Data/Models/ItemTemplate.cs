using MemoryPack;

namespace Data.Models
{
    [MemoryPackable]
    public partial class ItemTemplate
    {
        public ushort Id { get; set; }
        public string Name { get; set; }
        public ItemType Type { get; set; }
        public int MaxStack { get; set; }
        public ItemBaseData BaseData { get; set; }
    }
}
