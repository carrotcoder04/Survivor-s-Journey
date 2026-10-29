using Data.Models;
using MemoryPack;

namespace Network.Messages
{
    // Khớp SurvivalsJourneyServer.Network.Messages.AdminMessages, cùng thứ tự field.

    public enum CheatType : byte
    {
        Item,
        Currency,
    }

    /// <summary>Trả lời MessageTag.GetAdminInfo: tài khoản này có dùng được lệnh cheat không.</summary>
    [MemoryPackable]
    public partial class AdminInfo
    {
        public bool IsAdmin { get; set; }
    }

    /// <summary>
    /// Request MessageTag.Cheat (trả lời là InventoryResult). Item: thêm Amount cái TemplateId vào túi;
    /// Currency: cộng (dương) hoặc trừ (âm) Amount vàng/kim cương. Server tự kiểm tra quyền admin.
    /// </summary>
    [MemoryPackable]
    public partial class CheatRequest
    {
        public CheatType Type { get; set; }
        public ushort TemplateId { get; set; }
        public CurrencyType Currency { get; set; }
        public long Amount { get; set; }
    }
}
