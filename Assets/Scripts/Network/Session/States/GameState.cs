using Network.Extensions.MemoryPack;
using Network.Messages;

namespace Network.Session.States
{
    /// <summary>
    /// Đã chọn nhân vật: dùng cho các request về dữ liệu bền (profile, kho đồ, kết quả trận...)
    /// và xin vào phòng chơi. Backend cấp vé, vào phòng thì dùng Photon Fusion (không đi qua kết nối này).
    /// Thêm request mới: thêm tag trong <see cref="MessageTag"/> (khớp server) rồi xử lý trong <see cref="Handle"/>.
    /// </summary>
    public class GameState : IClientState
    {
        private readonly Client client;

        public GameState(Client client)
        {
            this.client = client;
        }

        public ClientStateId State => ClientStateId.Game;

        public Client Client => client;

        /// <summary>Đang chờ kết quả tạo/vào phòng, không gửi thêm request phòng.</summary>
        public bool IsRoomBusy { get; private set; }

        public void OnEnter()
        {
        }

        public bool ListRooms()
        {
            if (!client.IsConnected)
            {
                return false;
            }

            client.MemSend(MessageTag.ListRooms, new EmptyMessage());
            return true;
        }

        public bool CreateRoom() => SendRoomRequest(MessageTag.CreateRoom, new EmptyMessage());

        public bool QuickMatch() => SendRoomRequest(MessageTag.QuickMatch, new EmptyMessage());

        /// <summary>Hỏi vé vào lại trận đang chơi mà nhân vật đã rớt ra.</summary>
        public bool RejoinMatch() => SendRoomRequest(MessageTag.RejoinMatch, new EmptyMessage());

        public bool JoinRoom(string code)
        {
            return SendRoomRequest(MessageTag.JoinRoom, new JoinRoomRequest { Code = code?.Trim() ?? string.Empty });
        }

        /// <summary>Gửi một request túi đồ hoặc shop; kết quả về cùng tag.</summary>
        public bool Send<T>(MessageTag tag, T request)
        {
            if (!client.IsConnected)
            {
                return false;
            }

            client.MemSend(tag, request);
            return true;
        }

        private bool SendRoomRequest<T>(MessageTag tag, T request)
        {
            if (IsRoomBusy || !client.IsConnected)
            {
                return false;
            }

            IsRoomBusy = true;
            client.MemSend(tag, request);
            return true;
        }

        public void Handle(Message<MessageTag> message)
        {
            var manager = client.Manager;
            switch (message.Tag)
            {
                case MessageTag.ListRooms:
                {
                    var result = message.Reader.MemRead<RoomListResult>() ?? new RoomListResult();
                    manager.Invoke(() => manager.RaiseRoomList(result.Rooms ?? System.Array.Empty<RoomInfo>()));
                    break;
                }
                case MessageTag.GetCombatStats:
                {
                    var info = message.Reader.MemRead<CombatStatsInfo>() ?? new CombatStatsInfo();
                    manager.Invoke(() => manager.RaiseCombatStats(info.Stats));
                    break;
                }
                case MessageTag.MoveItem:
                case MessageTag.SplitItem:
                case MessageTag.DiscardItem:
                case MessageTag.EquipItem:
                case MessageTag.UnequipItem:
                {
                    var tag = message.Tag;
                    var result = message.Reader.MemRead<InventoryResult>() ?? new InventoryResult();
                    manager.Invoke(() => manager.RaiseInventoryResult(tag, result));
                    break;
                }
                case MessageTag.GetFriends:
                {
                    var result = message.Reader.MemRead<FriendListResult>() ?? new FriendListResult();
                    manager.Invoke(() => manager.RaiseFriendList(result));
                    break;
                }
                case MessageTag.SearchCharacters:
                {
                    var result = message.Reader.MemRead<SearchCharactersResult>() ?? new SearchCharactersResult();
                    manager.Invoke(() => manager.RaiseCharacterSearch(result));
                    break;
                }
                case MessageTag.SendFriendRequest:
                case MessageTag.AcceptFriend:
                case MessageTag.DeclineFriend:
                case MessageTag.RemoveFriend:
                {
                    var tag = message.Tag;
                    var result = message.Reader.MemRead<FriendActionResult>() ?? new FriendActionResult();
                    manager.Invoke(() => manager.RaiseFriendAction(tag, result));
                    break;
                }
                case MessageTag.InviteToRoom:
                {
                    var result = message.Reader.MemRead<FriendActionResult>() ?? new FriendActionResult();
                    manager.Invoke(() => manager.RaiseInviteResult(result));
                    break;
                }
                case MessageTag.RoomInvite:
                {
                    var invite = message.Reader.MemRead<RoomInviteMessage>();
                    if (invite != null)
                        manager.Invoke(() => manager.RaiseRoomInvite(invite));
                    break;
                }
                case MessageTag.FriendUpdate:
                    manager.Invoke(manager.RaiseFriendUpdate);
                    break;
                case MessageTag.ChatSend:
                {
                    var result = message.Reader.MemRead<ChatSendResult>() ?? new ChatSendResult();
                    manager.Invoke(() => manager.RaiseChatSendResult(result));
                    break;
                }
                case MessageTag.ChatMessage:
                {
                    var chat = message.Reader.MemRead<ChatMessage>();
                    if (chat != null)
                        manager.Invoke(() => manager.RaiseChatMessage(chat));
                    break;
                }
                case MessageTag.ChatHistory:
                {
                    var result = message.Reader.MemRead<ChatHistoryResult>() ?? new ChatHistoryResult();
                    manager.Invoke(() => manager.RaiseChatHistory(result.Messages ?? System.Array.Empty<ChatMessage>()));
                    break;
                }
                case MessageTag.LobbyEnter:
                {
                    var snapshot = message.Reader.MemRead<LobbySnapshot>() ?? new LobbySnapshot();
                    manager.Invoke(() => manager.RaiseLobbySnapshot(snapshot));
                    break;
                }
                case MessageTag.LobbyUpdate:
                {
                    var update = message.Reader.MemRead<LobbyUpdate>();
                    if (update != null)
                        manager.Invoke(() => manager.RaiseLobbyUpdate(update));
                    break;
                }
                case MessageTag.GetLeaderboard:
                {
                    var result = message.Reader.MemRead<LeaderboardResult>() ?? new LeaderboardResult();
                    manager.Invoke(() => manager.RaiseLeaderboard(result));
                    break;
                }
                case MessageTag.OpenGiftBox:
                {
                    var result = message.Reader.MemRead<OpenGiftBoxResult>() ?? new OpenGiftBoxResult();
                    manager.Invoke(() => manager.RaiseOpenGiftBoxResult(result));
                    break;
                }
                case MessageTag.MatchReward:
                {
                    var result = message.Reader.MemRead<MatchRewardResult>();
                    if (result != null)
                    {
                        manager.Invoke(() => manager.RaiseMatchReward(result));
                    }

                    break;
                }
                case MessageTag.GetAdminInfo:
                {
                    var info = message.Reader.MemRead<AdminInfo>() ?? new AdminInfo();
                    manager.Invoke(() => manager.RaiseAdminInfo(info));
                    break;
                }
                case MessageTag.Cheat:
                {
                    var result = message.Reader.MemRead<InventoryResult>() ?? new InventoryResult();
                    manager.Invoke(() => manager.RaiseCheatResult(result));
                    break;
                }
                case MessageTag.GetWarehouse:
                {
                    var info = message.Reader.MemRead<WarehouseInfo>() ?? new WarehouseInfo();
                    manager.Invoke(() => manager.RaiseWarehouseInfo(info));
                    break;
                }
                case MessageTag.ExpandWarehouse:
                {
                    var result = message.Reader.MemRead<ExpandWarehouseResult>() ?? new ExpandWarehouseResult();
                    manager.Invoke(() => manager.RaiseExpandWarehouseResult(result));
                    break;
                }
                case MessageTag.GetShop:
                {
                    var info = message.Reader.MemRead<ShopInfo>() ?? new ShopInfo();
                    manager.Invoke(() => manager.RaiseShopInfo(info));
                    break;
                }
                case MessageTag.BuyItem:
                case MessageTag.SellItem:
                {
                    var tag = message.Tag;
                    var result = message.Reader.MemRead<ShopResult>() ?? new ShopResult();
                    manager.Invoke(() => manager.RaiseShopResult(tag, result));
                    break;
                }
                case MessageTag.GetFusionRules:
                {
                    var info = message.Reader.MemRead<FusionRulesInfo>() ?? new FusionRulesInfo();
                    manager.Invoke(() => manager.RaiseFusionRules(info));
                    break;
                }
                case MessageTag.Fuse:
                {
                    var result = message.Reader.MemRead<FuseResult>() ?? new FuseResult();
                    manager.Invoke(() => manager.RaiseFuseResult(result));
                    break;
                }
                case MessageTag.GetUpgradeRules:
                {
                    var info = message.Reader.MemRead<UpgradeRulesInfo>() ?? new UpgradeRulesInfo();
                    manager.Invoke(() => manager.RaiseUpgradeRules(info));
                    break;
                }
                case MessageTag.UpgradeItem:
                {
                    var result = message.Reader.MemRead<UpgradeResult>() ?? new UpgradeResult();
                    manager.Invoke(() => manager.RaiseUpgradeResult(result));
                    break;
                }
                case MessageTag.CreateRoom:
                case MessageTag.JoinRoom:
                case MessageTag.QuickMatch:
                {
                    var result = message.Reader.MemRead<RoomTicketResult>() ?? new RoomTicketResult();
                    manager.Invoke(() =>
                    {
                        IsRoomBusy = false;
                        manager.RaiseRoomTicket(result);
                    });
                    break;
                }
                case MessageTag.RejoinMatch:
                {
                    var result = message.Reader.MemRead<RoomTicketResult>() ?? new RoomTicketResult();
                    manager.Invoke(() =>
                    {
                        IsRoomBusy = false;
                        manager.RaiseRejoinTicket(result);
                    });
                    break;
                }
            }
        }

        public void OnLeave()
        {
        }
    }
}
