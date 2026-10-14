using MemoryPack;

namespace Data.Models
{
    [MemoryPackable]
    public partial class ItemAttrs
    {
        public ushort? Level { get; set; }
        public short? Durability { get; set; }
    }
}
