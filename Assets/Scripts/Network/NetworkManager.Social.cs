using System;
using Network.Messages;

namespace Network
{
    /// <summary>
    /// Phần bạn bè và bảng xếp hạng của NetworkManager. Event gọi trên main thread.
    /// Backend gửi <see cref="OnFriendUpdate"/> khi danh sách bạn bè đổi từ phía người khác (lời mời mới, được chấp nhận,
    /// bị hủy kết bạn); khi đó gọi lại <see cref="GetFriends"/>.
    /// </summary>
    public partial class NetworkManager
    {
        public event Action<FriendListResult> OnFriendList;
        public event Action<SearchCharactersResult> OnCharacterSearch;

        /// <summary>Kết quả Send / Accept / Decline / Remove, kèm tag của request.</summary>
        public event Action<MessageTag, FriendActionResult> OnFriendAction;

        public event Action OnFriendUpdate;
        public event Action<LeaderboardResult> OnLeaderboard;

        /// <summary>Kết quả mời bạn vào phòng.</summary>
        public event Action<FriendActionResult> OnInviteResult;

        /// <summary>Một người bạn mời mình vào phòng chờ của họ.</summary>
        public event Action<RoomInviteMessage> OnRoomInvite;

        /// <summary>Mời bạn <paramref name="characterId"/> vào phòng chờ mình đang ở.</summary>
        public bool InviteToRoom(int characterId)
            => SendGame(MessageTag.InviteToRoom, new FriendActionRequest { CharacterId = characterId });

        public bool GetFriends() => SendGame(MessageTag.GetFriends, new EmptyMessage());

        public bool SearchCharacters(string name)
            => SendGame(MessageTag.SearchCharacters, new SearchCharactersRequest { Name = name?.Trim() ?? string.Empty });

        public bool SendFriendRequest(int characterId) => FriendAction(MessageTag.SendFriendRequest, characterId);

        public bool AcceptFriend(int characterId) => FriendAction(MessageTag.AcceptFriend, characterId);

        /// <summary>Từ chối lời mời nhận được, hoặc hủy lời mời mình đã gửi.</summary>
        public bool DeclineFriend(int characterId) => FriendAction(MessageTag.DeclineFriend, characterId);

        public bool RemoveFriend(int characterId) => FriendAction(MessageTag.RemoveFriend, characterId);

        public bool GetLeaderboard(bool friendsOnly)
            => SendGame(MessageTag.GetLeaderboard, new LeaderboardRequest { FriendsOnly = friendsOnly });

        private bool FriendAction(MessageTag tag, int characterId)
            => SendGame(tag, new FriendActionRequest { CharacterId = characterId });

        private void ResetSocialEvents()
        {
            OnFriendList = null;
            OnCharacterSearch = null;
            OnFriendAction = null;
            OnFriendUpdate = null;
            OnLeaderboard = null;
            OnInviteResult = null;
            OnRoomInvite = null;
        }

        internal void RaiseInviteResult(FriendActionResult result) => OnInviteResult?.Invoke(result);

        internal void RaiseRoomInvite(RoomInviteMessage invite) => OnRoomInvite?.Invoke(invite);

        internal void RaiseFriendList(FriendListResult result) => OnFriendList?.Invoke(result);

        internal void RaiseCharacterSearch(SearchCharactersResult result) => OnCharacterSearch?.Invoke(result);

        internal void RaiseFriendAction(MessageTag tag, FriendActionResult result)
        {
            OnFriendAction?.Invoke(tag, result);
            if (result.Success && result.List != null)
                OnFriendList?.Invoke(result.List);
        }

        internal void RaiseFriendUpdate() => OnFriendUpdate?.Invoke();

        internal void RaiseLeaderboard(LeaderboardResult result) => OnLeaderboard?.Invoke(result);
    }
}
