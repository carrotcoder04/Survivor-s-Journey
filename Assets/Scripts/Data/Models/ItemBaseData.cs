using MemoryPack;

namespace Data.Models
{
    /// <summary>Khớp SurvivalsJourneyServer.Data.Models.ItemBaseData (cùng thứ tự field).</summary>
    [MemoryPackable]
    public partial class ItemBaseData
    {
        public float? MaxHealth { get; set; }
        public float? MaxMana { get; set; }
        public float? Attack { get; set; }
        public float? Defense { get; set; }
        public float? CritRate { get; set; }
        public float? CritDamage { get; set; }
        public float? AttackSpeed { get; set; }
        public float? MoveSpeed { get; set; }
        public float? CooldownReduction { get; set; }
        public float? SkillDamage { get; set; }
    }
}
