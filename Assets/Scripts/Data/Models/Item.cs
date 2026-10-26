using MemoryPack;

namespace Data.Models
{
    [MemoryPackable]
    public partial class Item
    {
        public uint Id { get; set; }
        public ushort TemplateId { get; set; }
        [MemoryPackIgnore]
        public ItemTemplate Template { get; set; }
        public ContainerType Container { get; set; }
        public ushort Slot { get; set; }
        public int Quantity { get; set; } = 1;
        public ItemAttrs Attrs { get; set; }
    }
}
