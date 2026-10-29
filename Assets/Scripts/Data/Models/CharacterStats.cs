using MemoryPack;

namespace Data.Models
{
    /// <summary>
    /// Chỉ số gốc lưu trên server, mỗi field ứng với một Gameplay.Stats.CharacterStatId (cùng tên, cùng đơn vị).
    /// Khớp SurvivalsJourneyServer.Data.Models.CharacterStats (cùng thứ tự field).
    /// </summary>
    [MemoryPackable]
    public partial class CharacterStats
    {
        public float MaxHealth { get; set; }
        public float MaxMana { get; set; }
        public float Attack { get; set; }
        public float Defense { get; set; }
        public float CritRate { get; set; }
        public float CritDamage { get; set; }
        public float AttackSpeed { get; set; }
        public float MoveSpeed { get; set; }
        public float CooldownReduction { get; set; }
        public float SkillDamage { get; set; }
        public float HealthRegen { get; set; }
        public float ManaRegen { get; set; }
        public float LifeSteal { get; set; }
        public float DodgeRate { get; set; }
    }
}
