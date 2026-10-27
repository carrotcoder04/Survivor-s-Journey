namespace Data.Models
{
    /// <summary>
    /// Ô trang bị, khớp SurvivalsJourneyServer.Data.Models.EquipSlot (cùng thứ tự).
    /// Item đang mặc có Container = Equipped và Slot = giá trị enum này.
    /// </summary>
    public enum EquipSlot : byte
    {
        Weapon,
        Armor,
        Accessory,
    }
}
