using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using Network.Messages;
using Services;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Dedicated-server link to SurvivalsJourneyServer. Logs in with the shared secret, waits idle, runs the
    /// room the backend assigns (Fusion GameMode.Server, session name = room code), reports the room state back,
    /// and becomes idle again when the session ends. FusionLauncher reloads Home after every session, so each
    /// room runs on a fresh FusionLauncher that binds itself here.
    /// Lives on its own DontDestroyOnLoad object: the NetworkRunner destroys FusionNetworkRoot on shutdown.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    [DisallowMultipleComponent]
    public sealed class DedicatedServerBootstrap : MonoBehaviour
    {
        private const float LoginRetrySeconds = 5f;
        private const float RejectedLoginRetrySeconds = 30f;
        /// <summary>Everybody dropped out of a running match: how long the room waits for someone to rejoin.</summary>
        private const float RejoinGraceSeconds = 90f;

        private FusionLauncher _fusionLauncher;
        private NetworkManager _network;
        // Assigned by the backend, waiting for an idle FusionLauncher (Home is still reloading).
        private AssignMatchMessage _pendingMatch;
        private AssignMatchMessage _currentMatch;
        private bool _currentMatchReady;
        private bool _hasEverAcceptedClient;
        private bool _ending;
        private bool _loginPending;
        private float _nextLoginAt;
        private Coroutine _emptyRoomCoroutine;
        private Coroutine _abandonedMatchCoroutine;

        // Chỉ số backend trả cho trận hiện tại, theo CharacterId; và các id đã hỏi (đang chờ hoặc đã có).
        private readonly Dictionary<int, CharacterCombatSnapshot> _combatSnapshots = new Dictionary<int, CharacterCombatSnapshot>();
        private readonly HashSet<int> _requestedSnapshots = new HashSet<int>();

        public static DedicatedServerBootstrap Active { get; private set; }

        /// <summary>The room this server is running, or null when idle.</summary>
        public string CurrentRoomCode => _currentMatch?.Code;

        /// <summary>
        /// Creates the bootstrap on a dedicated object (first call) and binds the current FusionLauncher.
        /// </summary>
        public static DedicatedServerBootstrap CreateFor(FusionLauncher launcher)
        {
            if (Active == null)
            {
                GameObject host = new GameObject(nameof(DedicatedServerBootstrap));
                DontDestroyOnLoad(host);
                host.AddComponent<DedicatedServerBootstrap>();
            }

            Active?.Bind(launcher);
            return Active;
        }

        private void Awake()
        {
            if (!DedicatedServerLaunchOptions.IsDedicatedServerProcess || (Active != null && Active != this))
            {
                enabled = false;
                return;
            }

            Active = this;
            Application.runInBackground = true;
            DedicatedServerPresentationController.EnsureOn(gameObject);
        }

        private void Start()
        {
            if (Active != this)
                return;

            _network = GameServices.Instance != null ? GameServices.Instance.NetworkManager : null;
            if (_network == null)
            {
                Debug.LogError("[SERVER] GameServices/NetworkManager is missing; the dedicated server cannot reach the backend.", this);
                return;
            }

            _network.OnServerLoginResult += HandleLoginResult;
            _network.OnAssignMatch += HandleAssignMatch;
            _network.OnCombatSnapshot += HandleCombatSnapshot;
            Debug.Log($"[SERVER] Dedicated server mode. Waiting for backend login as '{DedicatedServerLaunchOptions.ServerName}'.");
        }

        private void Update()
        {
            if (Active != this || _network == null)
                return;

            // Log in (again) whenever the backend session is new: first connect, or reconnect that lost the session.
            if (_network.IsReady && !_network.IsGameServer && !_loginPending && Time.unscaledTime >= _nextLoginAt)
            {
                _loginPending = _network.ServerLogin(DedicatedServerLaunchOptions.Secret, DedicatedServerLaunchOptions.ServerName);
                _nextLoginAt = Time.unscaledTime + LoginRetrySeconds;
            }
        }

        private void OnDestroy()
        {
            if (Active != this)
                return;

            Active = null;
            Unbind();
            if (_network != null)
            {
                _network.OnServerLoginResult -= HandleLoginResult;
                _network.OnAssignMatch -= HandleAssignMatch;
                _network.OnCombatSnapshot -= HandleCombatSnapshot;
            }
        }

        /// <summary>
        /// Lets authoritative game-end code close the room. The server reports MatchClosed and becomes idle.
        /// </summary>
        public void EndMatch(string reason)
        {
            if (_currentMatch == null || _ending)
                return;

            _ending = true;
            Debug.Log($"[SERVER] Ending room {_currentMatch.Code}: {(string.IsNullOrWhiteSpace(reason) ? "GameFinished" : reason)}.");
            if (_fusionLauncher != null && _fusionLauncher.IsRunning)
                _fusionLauncher.Shutdown();
            else
                FinishCurrentMatch();
        }

        private void Bind(FusionLauncher launcher)
        {
            if (!enabled || launcher == null || _fusionLauncher == launcher)
                return;

            Unbind();
            _fusionLauncher = launcher;
            _fusionLauncher.SessionStarted += HandleFusionStarted;
            _fusionLauncher.SessionFailed += HandleFusionFailed;
            _fusionLauncher.SessionClosed += HandleFusionClosed;
            _fusionLauncher.AuthoritativeMatchStarted += HandleAuthoritativeMatchStarted;
            _fusionLauncher.AuthoritativeMatchEnded += HandleAuthoritativeMatchEnded;
            _fusionLauncher.ServerPlayerJoined += HandleServerPlayerJoined;
            _fusionLauncher.ServerPlayersChanged += HandleServerPlayersChanged;
            _fusionLauncher.ServerBecameEmpty += HandleServerBecameEmpty;

            // The previous launcher went away without a close event: that room is over.
            if (_currentMatch != null)
                FinishCurrentMatch();

            // Bind runs inside FusionLauncher.Awake while Home is loading; start on the next frame.
            StartCoroutine(StartPendingMatchNextFrame());
        }

        private IEnumerator StartPendingMatchNextFrame()
        {
            yield return null;
            TryStartPendingMatch();
        }

        private void Unbind()
        {
            if (_fusionLauncher == null)
                return;

            _fusionLauncher.SessionStarted -= HandleFusionStarted;
            _fusionLauncher.SessionFailed -= HandleFusionFailed;
            _fusionLauncher.SessionClosed -= HandleFusionClosed;
            _fusionLauncher.AuthoritativeMatchStarted -= HandleAuthoritativeMatchStarted;
            _fusionLauncher.AuthoritativeMatchEnded -= HandleAuthoritativeMatchEnded;
            _fusionLauncher.ServerPlayerJoined -= HandleServerPlayerJoined;
            _fusionLauncher.ServerPlayersChanged -= HandleServerPlayersChanged;
            _fusionLauncher.ServerBecameEmpty -= HandleServerBecameEmpty;
            _fusionLauncher = null;
        }

        private void HandleLoginResult(ServerLoginResult result)
        {
            _loginPending = false;
            if (result.Success)
            {
                Debug.Log($"[SERVER] Registered with the backend as {result.ServerId}. Idle, waiting for a room.");
                return;
            }

            _nextLoginAt = Time.unscaledTime + RejectedLoginRetrySeconds;
            string message = result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : "rejected";
            Debug.LogError($"[SERVER] Backend login failed: {message}. Check Match:ServerSecret on the backend and the dedicated server secret.");
        }

        private void HandleAssignMatch(AssignMatchMessage assignment)
        {
            if (_currentMatch != null || _pendingMatch != null)
            {
                Debug.LogWarning($"[SERVER] Rejected room {assignment.Code}: this server is busy.");
                _network?.ReportMatchReady(assignment.MatchId, false, "Server is busy.");
                return;
            }

            Debug.Log($"[SERVER] Backend assigned room {assignment.Code} ({assignment.MatchId}).");
            _pendingMatch = assignment;
            TryStartPendingMatch();
        }

        private void TryStartPendingMatch()
        {
            if (_pendingMatch == null || _currentMatch != null || _fusionLauncher == null || _fusionLauncher.IsRunning)
                return;

            AssignMatchMessage match = _pendingMatch;
            _pendingMatch = null;
            _currentMatch = match;
            _currentMatchReady = false;
            _hasEverAcceptedClient = false;
            _ending = false;

            if (!_fusionLauncher.StartDedicatedServer(
                    match.Code,
                    DedicatedServerLaunchOptions.Port,
                    match.Region,
                    match.TicketSecret,
                    match.MatchId,
                    match.TicketLifetimeSeconds,
                    match.MaxPlayers,
                    match.MinPlayers))
            {
                Debug.LogError($"[SERVER] Could not start room {match.Code}: {_fusionLauncher.LastError}");
                _network?.ReportMatchReady(match.MatchId, false, _fusionLauncher.LastError);
                _currentMatch = null;
                return;
            }

            Debug.Log($"[FUSION] Starting GameMode.Server for room {match.Code} in {match.Region}.");
        }

        private void HandleFusionStarted(string roomCode)
        {
            if (_currentMatch == null || !string.Equals(roomCode, _currentMatch.Code, StringComparison.Ordinal))
                return;

            _currentMatchReady = true;
            _network?.ReportMatchReady(_currentMatch.MatchId, true, string.Empty);
            Debug.Log($"[FUSION] Room {roomCode} is open.");
            if (_currentMatch.EmptyRoomTimeoutSeconds > 0)
                _emptyRoomCoroutine = StartCoroutine(EndIfRoomStaysEmpty(_currentMatch.EmptyRoomTimeoutSeconds));
        }

        private void HandleFusionFailed(string message)
        {
            if (_currentMatch == null)
                return;

            Debug.LogError($"[SERVER] Room {_currentMatch.Code} failed: {message}");
            if (!_currentMatchReady)
            {
                // The backend frees this server when the start fails.
                _network?.ReportMatchReady(_currentMatch.MatchId, false, message);
                ClearCurrentMatch();
                return;
            }

            FinishCurrentMatch();
        }

        private void HandleFusionClosed(string message)
        {
            if (_currentMatch != null)
                FinishCurrentMatch();
        }

        private void HandleAuthoritativeMatchStarted()
        {
            if (_currentMatch != null)
                _network?.ReportMatchStarted(_currentMatch.MatchId);
        }

        private void HandleAuthoritativeMatchEnded(string reason, MatchEndReport report)
        {
            ReportMatchResult(report);
            EndMatch(reason);
        }

        /// <summary>
        /// Gửi phần thưởng cuối trận (thắng hay thua) lên backend, backend cộng vào nhân vật thật.
        /// Phần thưởng chưa gắn item thật (itemId 0) thì bỏ; backend tự giới hạn và kiểm tra người chơi.
        /// </summary>
        private void ReportMatchResult(MatchEndReport report)
        {
            if (_currentMatch == null || report == null || _network == null)
                return;

            List<MatchPlayerReward> players = new List<MatchPlayerReward>();
            foreach (MatchEndPlayerReward reward in report.rewards ?? Array.Empty<MatchEndPlayerReward>())
            {
                if (reward == null || !int.TryParse(reward.userId, out int characterId))
                    continue;

                List<MatchRewardItem> items = new List<MatchRewardItem>();
                foreach (MatchEndRewardItem item in reward.items ?? Array.Empty<MatchEndRewardItem>())
                {
                    if (item != null && item.itemId > 0 && item.itemId <= ushort.MaxValue && item.amount > 0)
                        items.Add(new MatchRewardItem { TemplateId = (ushort)item.itemId, Quantity = item.amount });
                }

                List<MatchRewardItem> consumed = new List<MatchRewardItem>();
                foreach (MatchEndRewardItem item in reward.consumed ?? Array.Empty<MatchEndRewardItem>())
                {
                    if (item != null && item.itemId > 0 && item.itemId <= ushort.MaxValue && item.amount > 0)
                        consumed.Add(new MatchRewardItem { TemplateId = (ushort)item.itemId, Quantity = item.amount });
                }

                players.Add(new MatchPlayerReward
                {
                    CharacterId = characterId,
                    Gold = Math.Max(0, reward.gold),
                    Items = items.ToArray(),
                    Consumed = consumed.ToArray()
                });
            }

            _network.ReportMatchResult(new MatchResultMessage
            {
                MatchId = _currentMatch.MatchId,
                Victory = report.outcome == "Victory",
                WavesCleared = report.wavesCleared,
                TeamLevel = report.teamLevel,
                Players = players.ToArray()
            });
            Debug.Log($"[SERVER] Match {_currentMatch.Code} result sent: {report.outcome}, rewards for {players.Count} players.");
        }

        private void HandleServerPlayerJoined(PlayerRef _)
        {
            _hasEverAcceptedClient = true;
            StopEmptyRoomTimer();
            StopAbandonedMatchTimer();
        }

        private void HandleServerPlayersChanged(IReadOnlyList<string> userIds)
        {
            if (_currentMatch == null)
                return;

            List<int> characterIds = new List<int>(userIds.Count);
            foreach (string userId in userIds)
            {
                if (int.TryParse(userId, out int characterId))
                    characterIds.Add(characterId);
            }

            int leaderId = 0;
            LobbyManager lobby = _fusionLauncher != null ? _fusionLauncher.LobbyManager : null;
            if (lobby != null
                && lobby.RoomLeader.IsRealPlayer
                && _fusionLauncher.TryGetAdmittedUserId(lobby.RoomLeader, out string leaderUserId))
            {
                int.TryParse(leaderUserId, out leaderId);
            }

            _network?.ReportMatchPlayers(_currentMatch.MatchId, leaderId, characterIds.ToArray());
            RequestMissingCombatSnapshots(characterIds);
        }

        /// <summary>
        /// Hỏi backend chỉ số của các nhân vật chưa có trong <see cref="_combatSnapshots"/>.
        /// Gọi ở cuối <see cref="HandleServerPlayersChanged"/>, sau ReportMatchPlayers.
        /// </summary>
        private void RequestMissingCombatSnapshots(IReadOnlyList<int> characterIds)
        {
            if (_currentMatch == null || _network == null)
                return;

            foreach (int characterId in characterIds)
            {
                if (_requestedSnapshots.Add(characterId))
                    _network.RequestCombatSnapshot(_currentMatch.MatchId, characterId);
            }
        }

        /// <summary>
        /// Nhận chỉ số từ backend (đăng ký vào _network.OnCombatSnapshot trong Start, gỡ trong OnDestroy).
        /// Bỏ qua kết quả của trận khác; Success thì lưu vào <see cref="_combatSnapshots"/>.
        /// </summary>
        private void HandleCombatSnapshot(CombatSnapshotResult result)
        {
            if (_currentMatch == null || !string.Equals(result.MatchId, _currentMatch.MatchId, StringComparison.Ordinal))
                return;

            if (result.Success && result.Snapshot != null)
            {
                _combatSnapshots[result.CharacterId] = result.Snapshot;
                Debug.Log($"[SERVER] Combat stats for character {result.CharacterId} received.");
                return;
            }

            // Cho phép hỏi lại khi người chơi vào lại phòng; trong lúc đó nhân vật dùng chỉ số của prefab.
            _requestedSnapshots.Remove(result.CharacterId);
            Debug.LogWarning($"[SERVER] Backend has no combat stats for character {result.CharacterId}; using prefab stats.");
        }

        /// <summary>
        /// Chỉ số backend tính cho nhân vật trong trận hiện tại. False khi chưa về hoặc backend từ chối.
        /// GamePlayerSpawner gọi hàm này lúc spawn người chơi.
        /// </summary>
        public bool TryGetCombatSnapshot(int characterId, out CharacterCombatSnapshot snapshot)
        {
            return _combatSnapshots.TryGetValue(characterId, out snapshot);
        }

        private void HandleServerBecameEmpty()
        {
            if (!_hasEverAcceptedClient)
                return;

            // A running match keeps its characters for a while: the players may only have lost the connection.
            LobbyManager lobby = _fusionLauncher != null ? _fusionLauncher.LobbyManager : null;
            if (lobby != null && lobby.GameStarted)
            {
                if (_abandonedMatchCoroutine == null)
                {
                    Debug.Log($"[SERVER] Everybody left room {_currentMatch?.Code}; waiting {RejoinGraceSeconds:0}s for a rejoin.");
                    _abandonedMatchCoroutine = StartCoroutine(EndIfNobodyRejoins());
                }

                return;
            }

            EndMatch("AllPlayersLeft");
        }

        private IEnumerator EndIfNobodyRejoins()
        {
            yield return new WaitForSecondsRealtime(RejoinGraceSeconds);
            _abandonedMatchCoroutine = null;
            LobbyManager lobby = _fusionLauncher != null ? _fusionLauncher.LobbyManager : null;
            if (lobby == null || lobby.CountConnectedPlayers() == 0)
                EndMatch("AllPlayersLeft");
        }

        private void StopAbandonedMatchTimer()
        {
            if (_abandonedMatchCoroutine == null)
                return;

            StopCoroutine(_abandonedMatchCoroutine);
            _abandonedMatchCoroutine = null;
        }

        private IEnumerator EndIfRoomStaysEmpty(int seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            _emptyRoomCoroutine = null;
            if (!_hasEverAcceptedClient)
                EndMatch("EmptyRoomTimeout");
        }

        private void StopEmptyRoomTimer()
        {
            if (_emptyRoomCoroutine == null)
                return;

            StopCoroutine(_emptyRoomCoroutine);
            _emptyRoomCoroutine = null;
        }

        /// <summary>The Fusion session is gone: tell the backend this server is idle again.</summary>
        private void FinishCurrentMatch()
        {
            if (_currentMatch == null)
                return;

            _network?.ReportMatchClosed(_currentMatch.MatchId);
            Debug.Log($"[SERVER] Room {_currentMatch.Code} closed. Idle, waiting for a room.");
            ClearCurrentMatch();
        }

        private void ClearCurrentMatch()
        {
            StopEmptyRoomTimer();
            StopAbandonedMatchTimer();
            _combatSnapshots.Clear();
            _requestedSnapshots.Clear();
            _currentMatch = null;
            _currentMatchReady = false;
            _hasEverAcceptedClient = false;
            _ending = false;
            TryStartPendingMatch();
        }
    }
}
