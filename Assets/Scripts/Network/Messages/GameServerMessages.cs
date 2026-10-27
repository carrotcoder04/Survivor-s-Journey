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
}
