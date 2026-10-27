using MemoryPack;

namespace Network.Messages
{
    // Khớp SurvivalsJourneyServer.Network.Messages.UpgradeMessages, cùng thứ tự field.

    /// <summary>Chi phí và tỉ lệ để lên cấp Level.</summary>
    [MemoryPackable]
    public partial class UpgradeStepInfo
    {
        public int Level { get; set; }
        public int Materials { get; set; }
        public long Gold { get; set; }
        public float SuccessRate { get; set; }
        public bool DropOnFail { get; set; }
    }

    [MemoryPackable]
    public partial class UpgradeRulesInfo
    {
        public int MaxLevel { get; set; }
        public float BonusPerLevel { get; set; }
        public ushort MaterialTemplateId { get; set; }
        public UpgradeStepInfo[] Steps { get; set; } = System.Array.Empty<UpgradeStepInfo>();

        public UpgradeStepInfo StepTo(int level)
        {
            if (Steps == null)
                return null;

            foreach (var step in Steps)
            {
                if (step.Level == level)
                    return step;
            }

            return null;
        }

        /// <summary>Hệ số nhân chỉ số gốc của món ở cấp level, giống server.</summary>
        public float Multiplier(int level) => 1f + BonusPerLevel * level;
    }

    [MemoryPackable]
    public partial class UpgradeItemRequest
    {
        public uint ItemId { get; set; }
    }

    /// <summary>Success: request hợp lệ (đã trừ vàng, nguyên liệu). Upgraded: lên cấp thành công. Level: cấp hiện tại của món.</summary>
    [MemoryPackable]
    public partial class UpgradeResult : InventoryResult
    {
        public bool Upgraded { get; set; }
        public int Level { get; set; }
    }
}
