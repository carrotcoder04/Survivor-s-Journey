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

        /// <summary>
        /// Hỏi backend chỉ số chiến đấu của nhân vật <paramref name="characterId"/> trong phòng <paramref name="matchId"/>.
        /// Backend trả lời bằng <see cref="CombatSnapshotResult"/> cùng tag (xử lý trong <see cref="Handle"/>).
        /// </summary>
        public void RequestCombatSnapshot(string matchId, int characterId)
        {
            client.MemSend(MessageTag.GetCombatSnapshot, new CombatSnapshotRequest
            {
                MatchId = matchId ?? string.Empty,
                CharacterId = characterId,
            });
        }

        /// <summary>Kết quả và phần thưởng cuối trận; gửi trước <see cref="ReportClosed"/> để backend còn biết phòng.</summary>
        public void ReportResult(MatchResultMessage result)
        {
            client.MemSend(MessageTag.MatchResult, result);
        }

        public void ReportClosed(string matchId)
        {
            client.MemSend(MessageTag.MatchClosed, new MatchEventMessage { MatchId = matchId });
        }

        public void Handle(Message<MessageTag> message)
        {
            var manager = client.Manager;
            switch (message.Tag)
            {
                case MessageTag.AssignMatch:
                {
                    var assignment = message.Reader.MemRead<AssignMatchMessage>();
                    if (assignment != null)
                    {
                        manager.Invoke(() => manager.RaiseAssignMatch(assignment));
                    }

                    break;
                }
                case MessageTag.GetCombatSnapshot:
                {
                    var result = message.Reader.MemRead<CombatSnapshotResult>();
                    if (result != null)
                    {
                        manager.Invoke(() => manager.RaiseCombatSnapshot(result));
                    }

                    break;
                }
            }
        }

        public void OnLeave()
        {
        }
    }
}
