using System;
using Network.Messages;
using Network.Session.States;

namespace Network
{
    /// <summary>
    /// Phần Dedicated Server của NetworkManager: đăng nhập bằng secret chung, nhận phòng từ backend
    /// và báo lại trạng thái phòng. Chỉ dùng khi game chạy ở chế độ server. Event gọi trên main thread.
    /// </summary>
    public partial class NetworkManager
    {
        public event Action<ServerLoginResult> OnServerLoginResult;

        /// <summary>Backend giao một phòng cho server này.</summary>
        public event Action<AssignMatchMessage> OnAssignMatch;

        /// <summary>Đã đăng nhập với vai trò Dedicated Server (Client đang ở GameServerState).</summary>
        public bool IsGameServer => IsReady && Client.State is GameServerState;

        public bool ServerLogin(string secret, string serverName)
        {
            return IsReady && Client.State is AuthState auth && auth.ServerLogin(secret, serverName);
        }

        public void ReportMatchReady(string matchId, bool success, string error)
        {
            if (IsReady && Client.State is GameServerState state)
            {
                state.ReportReady(matchId, success, error);
            }
        }

        public void ReportMatchPlayers(string matchId, int leaderId, int[] characterIds)
        {
            if (IsReady && Client.State is GameServerState state)
            {
                state.ReportPlayers(matchId, leaderId, characterIds);
            }
        }

        public void ReportMatchStarted(string matchId)
        {
            if (IsReady && Client.State is GameServerState state)
            {
                state.ReportStarted(matchId);
            }
        }

        public void ReportMatchClosed(string matchId)
        {
            if (IsReady && Client.State is GameServerState state)
            {
                state.ReportClosed(matchId);
            }
        }

        private void ResetGameServerEvents()
        {
            OnServerLoginResult = null;
            OnAssignMatch = null;
        }

        internal void RaiseServerLoginResult(ServerLoginResult result)
        {
            OnServerLoginResult?.Invoke(result);
        }

        internal void RaiseAssignMatch(AssignMatchMessage assignment)
        {
            OnAssignMatch?.Invoke(assignment);
        }
    }
}
