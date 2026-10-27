using MemoryPack;

namespace Network.Messages
{
    /// <summary>Một phòng đang mở trong danh sách (MessageTag.ListRooms). Thứ tự field phải khớp server.</summary>
    [MemoryPackable]
    public partial class RoomInfo
    {
        public string Code { get; set; } = string.Empty;
        public string LeaderName { get; set; } = string.Empty;
        public int Players { get; set; }
        public int MaxPlayers { get; set; }
    }

    [MemoryPackable]
    public partial class RoomListResult
    {
        public RoomInfo[] Rooms { get; set; } = System.Array.Empty<RoomInfo>();
    }

    /// <summary>Vào phòng bằng mã (MessageTag.JoinRoom).</summary>
    [MemoryPackable]
    public partial class JoinRoomRequest
    {
        public string Code { get; set; } = string.Empty;
    }

    /// <summary>
    /// Trả lời CreateRoom / JoinRoom / QuickMatch: mã phòng, region Photon và vé vào phòng.
    /// Vé là connection token khi vào session Fusion có tên là <see cref="Code"/>.
    /// </summary>
    [MemoryPackable]
    public partial class RoomTicketResult : Result
    {
        public string Code { get; set; } = string.Empty;
        public string Region { get; set; } = string.Empty;
        public string Ticket { get; set; } = string.Empty;
    }
}
