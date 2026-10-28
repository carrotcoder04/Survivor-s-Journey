using System.Collections.Generic;
using MemoryPack;

namespace Data.Models
{
    /// <summary>Nhân vật của tài khoản, khớp SurvivalsJourneyServer.Data.Models.Character (cùng thứ tự field).</summary>
    [MemoryPackable]
    public partial class Character
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public CharacterClass Class { get; set; }
        public int Level { get; set; } = 1;
        public long Exp { get; set; }
        public long Gold { get; set; }
        public long Gem { get; set; }
        public CharacterStats Stats { get; set; } = new CharacterStats();
        public List<Item> Items { get; set; } = new List<Item>();

        /// <summary>Số ô kho hiện có (server luôn gửi số thực tế; &lt;= 0 coi như chưa biết).</summary>
        public int WarehouseSlots { get; set; }
    }
}
