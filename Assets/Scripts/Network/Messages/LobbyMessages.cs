using MemoryPack;

namespace Network.Messages
{
    /// <summary>MessageTag.LobbyEnter: vào map sảnh ở vị trí này. Trả lời LobbySnapshot. Thứ tự field phải khớp server.</summary>
    [MemoryPackable]
    public partial class LobbyEnterRequest
    {
        public float X { get; set; }
        public float Y { get; set; }
    }

    /// <summary>Một người đang đứng ở sảnh.</summary>
    [MemoryPackable]
    public partial class LobbyPlayerInfo
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public byte Class { get; set; }
        public int Level { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public bool Moving { get; set; }
        public bool FlipX { get; set; }
    }

    /// <summary>Trả lời LobbyEnter: kênh sảnh được xếp vào và những người khác đang ở kênh đó.</summary>
    [MemoryPackable]
    public partial class LobbySnapshot
    {
        public int Channel { get; set; }
        public LobbyPlayerInfo[] Players { get; set; } = System.Array.Empty<LobbyPlayerInfo>();
    }

    /// <summary>MessageTag.LobbyMove: vị trí mới của mình. Không có trả lời.</summary>
    [MemoryPackable]
    public partial class LobbyMoveRequest
    {
        public float X { get; set; }
        public float Y { get; set; }
        public bool Moving { get; set; }
        public bool FlipX { get; set; }
    }

    /// <summary>Vị trí mới của một người trong kênh.</summary>
    [MemoryPackable]
    public partial class LobbyPlayerMove
    {
        public int Id { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public bool Moving { get; set; }
        public bool FlipX { get; set; }
    }

    /// <summary>
    /// MessageTag.LobbyUpdate (backend đẩy xuống mỗi nhịp ~150 ms): ai rời kênh, ai mới vào, ai vừa đi.
    /// Xử lý theo thứ tự Left, Joined, Moved và bỏ qua chính mình.
    /// </summary>
    [MemoryPackable]
    public partial class LobbyUpdate
    {
        public int[] Left { get; set; } = System.Array.Empty<int>();
        public LobbyPlayerInfo[] Joined { get; set; } = System.Array.Empty<LobbyPlayerInfo>();
        public LobbyPlayerMove[] Moved { get; set; } = System.Array.Empty<LobbyPlayerMove>();
    }
}
