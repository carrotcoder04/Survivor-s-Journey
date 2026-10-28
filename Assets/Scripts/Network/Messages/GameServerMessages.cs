using Data.Models;
using MemoryPack;

namespace Network.Messages
{
    /// <summary>Dedicated Server đăng nhập (MessageTag.ServerLogin) thay cho đăng nhập tài khoản.</summary>
    [MemoryPackable]
    public partial class ServerLoginRequest
    {
        public string Secret { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    [MemoryPackable]
    public partial class ServerLoginResult : Result
    {
        public string ServerId { get; set; } = string.Empty;
    }

    /// <summary>Backend giao một phòng cho Dedicated Server đang rảnh (MessageTag.AssignMatch).</summary>
    [MemoryPackable]
    public partial class AssignMatchMessage
    {
        public string MatchId { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Region { get; set; } = string.Empty;

        /// <summary>Key ký vé vào phòng, chỉ dùng cho trận này.</summary>
        public string TicketSecret { get; set; } = string.Empty;
        public int MaxPlayers { get; set; }
        public int MinPlayers { get; set; }
        public int TicketLifetimeSeconds { get; set; }
        public int EmptyRoomTimeoutSeconds { get; set; }
    }

    /// <summary>Báo backend đã mở (hoặc không mở được) session Fusion (MessageTag.MatchReady).</summary>
    [MemoryPackable]
    public partial class MatchReadyMessage
    {
        public string MatchId { get; set; } = string.Empty;
        public bool Success { get; set; }
        public string Error { get; set; } = string.Empty;
    }

    /// <summary>Nhân vật đang ở trong phòng, gửi mỗi khi có người vào/ra (MessageTag.MatchPlayers).</summary>
    [MemoryPackable]
    public partial class MatchPlayersMessage
    {
        public string MatchId { get; set; } = string.Empty;
        public int LeaderId { get; set; }
        public int[] CharacterIds { get; set; } = System.Array.Empty<int>();
    }

    /// <summary>Dùng cho MessageTag.MatchStarted và MessageTag.MatchClosed.</summary>
    [MemoryPackable]
    public partial class MatchEventMessage
    {
        public string MatchId { get; set; } = string.Empty;
    }

    // Khớp SurvivalsJourneyServer (GameServerMessages, Game/Stats/CharacterCombatSnapshot), cùng thứ tự field.

    /// <summary>Dedicated Server hỏi chỉ số chiến đấu của nhân vật đang ở trong phòng (MessageTag.GetCombatSnapshot).</summary>
    [MemoryPackable]
    public partial class CombatSnapshotRequest
    {
        public string MatchId { get; set; } = string.Empty;
        public int CharacterId { get; set; }
    }

    /// <summary>
    /// Trả lời MessageTag.GetCombatSnapshot. Success = false (Snapshot null) khi phòng không khớp, nhân vật
    /// không thuộc phòng hoặc không tìm thấy: khi đó dùng chỉ số mặc định của prefab.
    /// </summary>
    [MemoryPackable]
    public partial class CombatSnapshotResult : Result
    {
        public string MatchId { get; set; } = string.Empty;
        public int CharacterId { get; set; }
        public CharacterCombatSnapshot Snapshot { get; set; }
    }

    /// <summary>Dữ liệu chiến đấu của nhân vật do backend tính, chỉ đọc.</summary>
    [MemoryPackable]
    public partial class CharacterCombatSnapshot
    {
        public int CharId { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Level { get; set; }

        /// <summary>Chỉ số cuối cùng: chỉ số gốc cộng đồ đang mặc (đã tính cấp nâng cấp). Không cộng đồ thêm lần nữa.</summary>
        public CharacterStats Stats { get; set; } = new CharacterStats();

        /// <summary>Đồ đang mặc, chỉ để hiển thị (model vũ khí, hiệu ứng).</summary>
        public EquippedItemInfo[] Equipment { get; set; } = System.Array.Empty<EquippedItemInfo>();

        public System.DateTime CreatedAt { get; set; }
    }

    [MemoryPackable]
    public partial class EquippedItemInfo
    {
        public EquipSlot Slot { get; set; }
        public uint ItemId { get; set; }
        public ushort TemplateId { get; set; }

        /// <summary>Cấp nâng cấp (+N).</summary>
        public ushort Level { get; set; }
    }
}
