using Network.Extensions.MemoryPack;
using Network.Messages;

namespace Network.Session.States
{
    /// <summary>
    /// Kết nối của Dedicated Server (Unity Editor bật chế độ server hoặc bản build server) sau khi ServerLogin.
    /// Nhận phòng qua MessageTag.AssignMatch và báo lại trạng thái phòng cho backend.
    /// </summary>
    public class GameServerState : IClientState
    {
        private readonly Client client;

        public GameServerState(Client client)
        {
            this.client = client;
        }

        public ClientStateId State => ClientStateId.GameServer;

        public void OnEnter()
        {
        }

        public void ReportReady(string matchId, bool success, string error)
        {
            client.MemSend(MessageTag.MatchReady, new MatchReadyMessage
            {
                MatchId = matchId,
                Success = success,
                Error = error ?? string.Empty,
            });
        }

        public void ReportPlayers(string matchId, int leaderId, int[] characterIds)
        {
            client.MemSend(MessageTag.MatchPlayers, new MatchPlayersMessage
            {
                MatchId = matchId,
                LeaderId = leaderId,
                CharacterIds = characterIds ?? System.Array.Empty<int>(),
            });
        }

        public void ReportStarted(string matchId)
        {
            client.MemSend(MessageTag.MatchStarted, new MatchEventMessage { MatchId = matchId });
        }

        public void ReportClosed(string matchId)
        {
            client.MemSend(MessageTag.MatchClosed, new MatchEventMessage { MatchId = matchId });
        }

        public void Handle(Message<MessageTag> message)
        {
            if (message.Tag != MessageTag.AssignMatch)
            {
                return;
            }

            var assignment = message.Reader.MemRead<AssignMatchMessage>();
            if (assignment == null)
            {
                return;
            }

            var manager = client.Manager;
            manager.Invoke(() => manager.RaiseAssignMatch(assignment));
        }

        public void OnLeave()
        {
        }
    }
}
