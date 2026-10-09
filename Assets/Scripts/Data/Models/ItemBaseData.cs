using MemoryPack;

namespace Data.Models
{
    [MemoryPackable]
    public partial class ItemBaseData
    {
        public float? MaxHealth { get; set; }
        public float? MaxMana { get; set; }
        public float? Attack { get; set; }
        public float? Defense { get; set; }
    }
}
