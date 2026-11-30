using System;
using Network.Messages;
using Network.Session.States;

namespace Network
{
    /// <summary>
    /// Phần phòng chơi của NetworkManager: xem danh sách phòng, tạo phòng, vào bằng mã, ghép nhanh.
    /// Backend trả về vé vào phòng; vào phòng thì dùng FusionLauncher.JoinDedicatedRoom. Event gọi trên main thread.
    /// </summary>
    public partial class NetworkManager
    {
        public event Action<RoomInfo[]> OnRoomList;

        /// <summary>Kết quả CreateRoom / JoinRoom / QuickMatch.</summary>
        public event Action<RoomTicketResult> OnRoomTicket;

        /// <summary>Kết quả RejoinMatch: vé vào lại trận đang chơi, hoặc Success = false khi không có trận nào.</summary>
        public event Action<RoomTicketResult> OnRejoinTicket;

        /// <summary>Đang chờ kết quả tạo/vào phòng.</summary>
        public bool IsRoomBusy => IsReady && Client.State is GameState state && state.IsRoomBusy;

        public bool ListRooms()
        {
            return IsReady && Client.State is GameState state && state.ListRooms();
        }

        public bool CreateRoom()
        {
            return IsReady && Client.State is GameState state && state.CreateRoom();
        }

        public bool JoinRoom(string code)
        {
            return IsReady && Client.State is GameState state && state.JoinRoom(code);
        }

        public bool QuickMatch()
        {
            return IsReady && Client.State is GameState state && state.QuickMatch();
        }

        /// <summary>Hỏi backend vé vào lại trận đang chơi (rớt mạng hoặc tắt game giữa trận).</summary>
        public bool RejoinMatch()
        {
            return IsReady && Client.State is GameState state && state.RejoinMatch();
        }

        private void ResetRoomEvents()
        {
            OnRoomList = null;
            OnRoomTicket = null;
            OnRejoinTicket = null;
        }

        internal void RaiseRejoinTicket(RoomTicketResult result)
        {
            OnRejoinTicket?.Invoke(result);
        }

        internal void RaiseRoomList(RoomInfo[] rooms)
        {
            OnRoomList?.Invoke(rooms);
        }

        internal void RaiseRoomTicket(RoomTicketResult result)
        {
            OnRoomTicket?.Invoke(result);
        }
    }
}
