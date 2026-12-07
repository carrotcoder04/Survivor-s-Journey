namespace Network
{
    /// <summary>Phải khớp SurvivalsJourneyServer.Network.MessageTag bên server.</summary>
    public enum MessageTag
    {
        /// <summary>Request và response dùng chung tag này.</summary>
        Ping = 10,
        Pause = 11,

        Connect = 21,
        ConnectResult = 22,

        ChangeLanguage = 30,

        /// <summary>Request và response dùng chung tag (AuthRequest / AuthResult).</summary>
        Login = 40,
        Register = 41,

        // CharacterState. Request và response dùng chung tag.
        GetCharacter = 50,
        CreateCharacter = 51,
        EnterGame = 52,

        // GameState: chỉ dữ liệu bền (profile, kết quả trận, kho đồ...). Gameplay trong trận do Photon lo.
        GetCombatStats = 60,
        MoveItem = 61,
        SplitItem = 62,
        DiscardItem = 63,
        EquipItem = 64,
        UnequipItem = 65,
        /// <summary>Request EmptyMessage, response WarehouseInfo.</summary>
        GetWarehouse = 66,
        /// <summary>Request EmptyMessage, response ExpandWarehouseResult (trừ Gem, thêm ô kho).</summary>
        ExpandWarehouse = 67,

        // GameState: lệnh cheat cho admin. Request và response dùng chung tag.
        /// <summary>Request EmptyMessage, response AdminInfo.</summary>
        GetAdminInfo = 120,
        /// <summary>Request CheatRequest, response InventoryResult.</summary>
        Cheat = 121,

        // GameState: phòng chơi (Game Session Manager). Request và response dùng chung tag.
        ListRooms = 70,
        CreateRoom = 71,
        JoinRoom = 72,
        QuickMatch = 73,
        /// <summary>Backend gửi xuống khi trận kết thúc và phần thưởng đã vào túi (MatchRewardResult).</summary>
        MatchReward = 74,
        /// <summary>Vé vào lại trận đang chơi đã rớt mạng (EmptyMessage -> RoomTicketResult). Không có trận thì Success = false.</summary>
        RejoinMatch = 75,

        // Dedicated Server. ServerLogin gửi từ AuthState, các tag còn lại thuộc GameServerState.
        ServerLogin = 80,
        /// <summary>Backend gửi xuống Dedicated Server.</summary>
        AssignMatch = 81,
        MatchReady = 82,
        MatchPlayers = 83,
        MatchStarted = 84,
        MatchClosed = 85,
        /// <summary>Dedicated Server hỏi backend chỉ số chiến đấu của một nhân vật trong phòng. Request và response dùng chung tag.</summary>
        GetCombatSnapshot = 86,
        /// <summary>Dedicated Server báo kết quả và phần thưởng cuối trận (thắng hay thua), gửi trước MatchClosed. Không trả lời.</summary>
        MatchResult = 87,

        // GameState: shop. Request và response dùng chung tag.
        GetShop = 90,
        BuyItem = 91,
        SellItem = 92,

        // GameState: ghép trang bị. Request và response dùng chung tag.
        GetFusionRules = 100,
        Fuse = 101,

        // GameState: nâng cấp trang bị. Request và response dùng chung tag.
        GetUpgradeRules = 110,
        UpgradeItem = 111,

        // GameState: mở rương. Request và response dùng chung tag.
        /// <summary>Request OpenGiftBoxRequest, response OpenGiftBoxResult.</summary>
        OpenGiftBox = 130,

        // GameState: bạn bè và xếp hạng. Request và response dùng chung tag.
        GetFriends = 140,
        SearchCharacters = 141,
        SendFriendRequest = 142,
        AcceptFriend = 143,
        DeclineFriend = 144,
        RemoveFriend = 145,
        /// <summary>Backend báo danh sách bạn bè vừa đổi; client hỏi lại GetFriends.</summary>
        FriendUpdate = 146,
        /// <summary>Request FriendActionRequest (bạn được mời), response FriendActionResult.</summary>
        InviteToRoom = 147,
        /// <summary>Backend gửi xuống người được mời (RoomInviteMessage).</summary>
        RoomInvite = 148,
        GetLeaderboard = 150,

        // Chat ở sảnh.
        /// <summary>Request ChatSendRequest, response ChatSendResult. Tin đã gửi về qua ChatMessage.</summary>
        ChatSend = 160,
        /// <summary>Backend đẩy xuống một tin (ChatMessage).</summary>
        ChatMessage = 161,
        /// <summary>Request EmptyMessage, response ChatHistoryResult.</summary>
        ChatHistory = 162,

        // Nhìn thấy nhau ở map sảnh (Home).
        /// <summary>Request LobbyEnterRequest, response LobbySnapshot.</summary>
        LobbyEnter = 170,
        /// <summary>Request LobbyMoveRequest, không có trả lời.</summary>
        LobbyMove = 171,
        /// <summary>Request EmptyMessage, không có trả lời.</summary>
        LobbyLeave = 172,
        /// <summary>Backend đẩy xuống người trong kênh sảnh (LobbyUpdate).</summary>
        LobbyUpdate = 173,
    }
}
