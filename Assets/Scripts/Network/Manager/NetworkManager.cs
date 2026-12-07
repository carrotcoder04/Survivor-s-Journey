using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Localizations;
using Network.Extensions.MemoryPack;
using Network.Handshake;
using Network.Messages;
using Network.Session;
using Network.Session.Handlers;
using Network.Session.States;
using UnityEngine;
using NativeTcp = System.Net.Sockets.TcpClient;

namespace Network
{
    /// <summary>
    /// Asset cấu hình + quản lý kết nối tới SurvivalsJourneyServer (tài khoản, nhân vật, dữ liệu bền).
    /// Gameplay trong trận do Photon Fusion lo, không đi qua kết nối này.
    /// GameServices gọi Initialize/Tick/Shutdown thông qua GameServicesRunner thay cho Start/Update/OnDestroy của MonoBehaviour.
    /// </summary>
    [CreateAssetMenu(fileName = "NetworkManager", menuName = "Services/NetworkManager")]
    public partial class NetworkManager : ScriptableObject
    {
        [Tooltip("Dùng trong Editor và bản Development Build.")]
        [SerializeField] private ServerEnvironment devEnvironment;

        [Tooltip("Dùng trong bản build release (không bật Development Build).")]
        [SerializeField] private ServerEnvironment releaseEnvironment;

        [Header("Connection")]
        [SerializeField] private float connectTimeoutSeconds = 10f;
        [Tooltip("Tự kết nối tới server của môi trường hiện tại khi game chạy.")]
        [SerializeField] private bool connectOnStart = true;

        [Header("Heartbeat")]
        [Tooltip("Khoảng cách giữa hai lần gửi Ping.")]
        [SerializeField] private float pingIntervalSeconds = 5f;
        [Tooltip("Không nhận được Ping trả về trong khoảng này thì coi như mất kết nối.")]
        [SerializeField] private float pongTimeoutSeconds = 15f;
        [Tooltip("Sau khi app quay lại từ nền, chờ Ping trả về tối đa chừng này rồi mới coi socket cũ là chết.")]
        [SerializeField] private float resumeCheckSeconds = 3f;

        [Header("Reconnect")]
        [Tooltip("Thử kết nối lại trong khoảng này, nên nhỏ hơn SessionGraceSeconds của server.")]
        [SerializeField] private float reconnectWindowSeconds = 55f;
        [SerializeField] private float maxReconnectDelaySeconds = 8f;

        private readonly Queue<Action> actions = new Queue<Action>();
        private readonly List<Action> running = new List<Action>();
        private HandshakeClient handshake;
        private LanguageManager languageManager;
        private bool isActive;

        private string sessionToken;
        private bool disconnectRequested;

        private float lastTickAt;
        private float lastPingAt;
        private float lastPongAt;
        private float pongDeadline;

        private bool reconnecting;
        private int reconnectAttempt;
        private float reconnectUntil;
        private float nextReconnectAt;

        public static bool IsDev
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return true;
#else
                return false;
#endif
            }
        }

        public ServerEnvironment Environment => IsDev ? devEnvironment : releaseEnvironment;

        /// <summary>Địa chỉ server của môi trường hiện tại.</summary>
        public ServerAddress Server => Environment != null ? Environment.Address : null;

        public int Id { get; private set; }
        public string Key { get; private set; }
        public bool IsConnecting { get; private set; }

        public Client Client { get; private set; }

        public bool IsReady => Client != null && Client.IsConnected;

        public bool IsActive => isActive;

        /// <summary>Đang mất kết nối và tự thử kết nối lại vào phiên cũ.</summary>
        public bool IsReconnecting => reconnecting;

        /// <summary>Độ trễ khứ hồi của lần Ping gần nhất (ms).</summary>
        public int LatencyMs { get; private set; }

        /// <summary>Kết quả Connect. Thành công thì ngay sau đó có <see cref="OnReady"/> hoặc <see cref="OnReconnected"/>.</summary>
        public event Action<ConnectResult> OnConnectResult;

        public event Action<Client> OnReady;

        /// <summary>Mất kết nối hẳn: tự ngắt, hết thời gian thử lại, hoặc server không còn giữ phiên.</summary>
        public event Action OnDisconnected;

        /// <summary>Bắt đầu một lần thử kết nối lại (tham số là lần thử thứ mấy). Nên hiện "Đang kết nối lại…".</summary>
        public event Action<int> OnReconnecting;

        /// <summary>
        /// Kết nối lại xong. true: vào lại đúng phiên cũ, mọi thứ chạy tiếp.
        /// false: server không còn giữ phiên, đã có Client mới ở bước đăng nhập (OnReady cũng được gọi).
        /// </summary>
        public event Action<bool> OnReconnected;
        public event Action<ChangeLanguageResult> OnChangeLanguageResult;

        /// <summary>Kết quả đăng nhập / đăng ký. Success thì client đã sang CharacterState.</summary>
        public event Action<AuthResult> OnAuthResult;

        /// <summary>Tài khoản đã đăng nhập; 0 khi chưa đăng nhập.</summary>
        public int UserId { get; private set; }

        internal void Initialize(LanguageManager languages)
        {
            if (isActive)
            {
                return;
            }

            ResetRuntimeState();
            languageManager = languages;
            languageManager.EnsureInit();
            languageManager.OnLanguageChanged += HandleLanguageChanged;
            isActive = true;

            if (connectOnStart)
            {
                _ = Connect();
            }
        }

        internal void Shutdown()
        {
            if (!isActive)
            {
                return;
            }

            isActive = false;
            languageManager.OnLanguageChanged -= HandleLanguageChanged;
            handshake?.Disconnect();
            Client?.Disconnect();
            ResetRuntimeState();
        }

        /// <summary>
        /// ScriptableObject sống qua nhiều lần Play trong Editor, nên dọn state runtime
        /// và event để không giữ lại kết nối hay subscriber cũ.
        /// </summary>
        private void ResetRuntimeState()
        {
            lock (actions)
            {
                actions.Clear();
            }

            running.Clear();
            handshake = null;
            Client = null;
            Id = 0;
            Key = null;
            IsConnecting = false;
            sessionToken = null;
            disconnectRequested = false;
            reconnecting = false;
            reconnectAttempt = 0;
            lastTickAt = 0f;
            lastPingAt = 0f;
            lastPongAt = 0f;
            pongDeadline = 0f;
            LatencyMs = 0;
            OnReconnecting = null;
            OnReconnected = null;
            OnConnectResult = null;
            OnReady = null;
            OnDisconnected = null;
            OnChangeLanguageResult = null;
            OnAuthResult = null;
            UserId = 0;
            ResetCharacterState(true);
            ResetRoomEvents();
            ResetChatEvents();
            ResetLobbyEvents();
            ResetInventoryEvents();
            ResetAdminEvents();
            ResetGameServerEvents();
            ResetSocialEvents();
        }

        internal void Tick()
        {
            RunActions();
            var now = Time.realtimeSinceStartup;
            // Một frame kéo dài bất thường nghĩa là app vừa bị treo hoặc nằm nền (realtime vẫn chạy).
            if (lastTickAt > 0f && now - lastTickAt > pongTimeoutSeconds)
            {
                OnResumedFromBackground(now);
            }

            lastTickAt = now;
            UpdateHeartbeat(now);
            UpdateReconnect(now);
        }

        private void RunActions()
        {
            lock (actions)
            {
                if (actions.Count == 0)
                {
                    return;
                }

                running.AddRange(actions);
                actions.Clear();
            }

            foreach (var action in running)
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }

            running.Clear();
        }

        /// <summary>Chạy <paramref name="action"/> trên main thread ở lần Tick tới.</summary>
        public void Invoke(Action action)
        {
            lock (actions)
            {
                actions.Enqueue(action);
            }
        }

        public async Task Connect()
        {
            if (!isActive || IsConnecting || IsReady)
            {
                return;
            }

            IsConnecting = true;
            disconnectRequested = false;
            // Còn phiên cũ (đang chờ kết nối lại) thì xin server gắn vào phiên đó.
            var resumeClient = sessionToken != null ? Client : null;
            var resumeToken = resumeClient != null ? sessionToken : null;
            var server = Server;
            var mode = IsDev ? "Dev" : "Release";
            NativeTcp socket = null;
            try
            {
                if (server == null || string.IsNullOrWhiteSpace(server.Host))
                {
                    throw new InvalidOperationException($"{mode} server address is not configured");
                }

                socket = new NativeTcp { NoDelay = true };
                var connectTask = socket.ConnectAsync(server.Host, server.Port);
                var timeout = (int)(Mathf.Max(1f, connectTimeoutSeconds) * 1000f);
                if (await Task.WhenAny(connectTask, Task.Delay(timeout)) != connectTask)
                {
                    _ = connectTask.ContinueWith(t => { }, TaskContinuationOptions.OnlyOnFaulted);
                    throw new TimeoutException($"Connect timeout after {connectTimeoutSeconds:0.##}s");
                }

                await connectTask;
                if (!isActive)
                {
                    IsConnecting = false;
                    socket.Close();
                    return;
                }

                languageManager.EnsureInit();
                handshake = new HandshakeClient(socket, this, languageManager.CurrentLanguageType,
                    resumeClient, resumeToken);
            }
            catch (Exception e)
            {
                socket?.Close();
                IsConnecting = false;
                Debug.LogWarning($"Connect to {mode} server {server} failed: {e.Message}");
                if (reconnecting)
                {
                    // Lỗi trong lúc tự kết nối lại: vòng thử lại tự xử lý, không báo lỗi cho UI mỗi lần.
                    return;
                }

                OnConnectResult?.Invoke(new ConnectResult
                {
                    Success = false,
                    Messages = new[] { GetLocalText(TextKeys.ConnectFailed) },
                });
            }
        }

        /// <summary>Ngắt chủ động (đăng xuất): không tự kết nối lại.</summary>
        public void Disconnect()
        {
            disconnectRequested = true;
            reconnecting = false;
            sessionToken = null;
            handshake?.Disconnect();
            Client?.Disconnect();
        }

        /// <summary>GameServicesRunner gọi khi app vào nền (true) hoặc quay lại (false).</summary>
        internal void ApplicationPause(bool paused)
        {
            var now = Time.realtimeSinceStartup;
            if (paused)
            {
                // Gửi ngay trong callback: sau khi hàm này trả về, mobile có thể đóng băng app bất kỳ lúc nào.
                if (IsReady)
                {
                    Client.MemSend(MessageTag.Pause, new PauseMessage());
                }

                return;
            }

            OnResumedFromBackground(now);
        }

        /// <summary>
        /// Không tin socket cũ còn sống sau khi app quay lại: gửi Ping ngay và chỉ chờ Pong một lúc ngắn.
        /// </summary>
        private void OnResumedFromBackground(float now)
        {
            lastTickAt = now;
            if (reconnecting)
            {
                // Thời gian nằm nền không tính vào khoảng thử lại.
                reconnectUntil = now + reconnectWindowSeconds;
                nextReconnectAt = now;
                return;
            }

            if (!IsReady)
            {
                return;
            }

            lastPongAt = now;
            pongDeadline = now + resumeCheckSeconds;
            SendPing(now);
        }

        private void UpdateHeartbeat(float now)
        {
            if (!IsReady)
            {
                return;
            }

            if (now - lastPingAt >= pingIntervalSeconds)
            {
                SendPing(now);
            }

            var timedOut = now - lastPongAt > pongTimeoutSeconds || (pongDeadline > 0f && now > pongDeadline);
            if (timedOut)
            {
                Debug.LogWarning("Không nhận được phản hồi từ server, ngắt để kết nối lại");
                pongDeadline = 0f;
                // OnDisconnected của Client sẽ bắt đầu vòng kết nối lại.
                Client.Disconnect();
            }
        }

        private void SendPing(float now)
        {
            lastPingAt = now;
            Client.MemSend(MessageTag.Ping, new PingMessage { Time = NowMs() });
        }

        internal void HandlePong(long sentAtMs)
        {
            var now = Time.realtimeSinceStartup;
            lastPongAt = now;
            pongDeadline = 0f;
            if (sentAtMs > 0)
            {
                LatencyMs = (int)Math.Max(0, NowMs() - sentAtMs);
            }
        }

        private static long NowMs() => (long)(Time.realtimeSinceStartupAsDouble * 1000d);

        private void BeginReconnect()
        {
            var now = Time.realtimeSinceStartup;
            reconnecting = true;
            reconnectAttempt = 0;
            reconnectUntil = now + reconnectWindowSeconds;
            nextReconnectAt = now;
        }

        private void UpdateReconnect(float now)
        {
            if (!reconnecting || IsConnecting || handshake != null || now < nextReconnectAt)
            {
                return;
            }

            if (now > reconnectUntil)
            {
                Debug.LogWarning("Kết nối lại thất bại, hết thời gian thử");
                GiveUpSession();
                return;
            }

            reconnectAttempt++;
            var delay = Mathf.Min(Mathf.Pow(2f, reconnectAttempt - 1), maxReconnectDelaySeconds);
            nextReconnectAt = now + delay;
            OnReconnecting?.Invoke(reconnectAttempt);
            _ = Connect();
        }

        /// <summary>Bỏ phiên cũ: từ đây phải kết nối và đăng nhập lại từ đầu.</summary>
        private void GiveUpSession()
        {
            reconnecting = false;
            sessionToken = null;
            Client = null;
            OnDisconnected?.Invoke();
        }

        private string GetLocalText(string key)
        {
            var language = languageManager != null ? languageManager.Current : null;
            return language != null ? language.GetText(key) : string.Empty;
        }

        private void HandleLanguageChanged(Language language)
        {
            SyncLanguage();
        }

        private void SyncLanguage()
        {
            if (!IsReady)
            {
                return;
            }

            Client.GetHandler<LanguageHandler>()?.Sync(languageManager.CurrentLanguageType);
        }

        /// <summary>Gọi trên thread đọc socket khi nhận ConnectResult.</summary>
        internal void HandshakeConnectResult(HandshakeClient source, ConnectResult result)
        {
            if (!result.Success)
            {
                Invoke(() => OnConnectResult?.Invoke(result));
                source.Disconnect();
                return;
            }

            // Gắn socket ngay trên thread đọc, để message tiếp theo đi đúng vào Client.
            var resumed = result.Resumed && source.ResumeClient != null;
            var client = resumed ? source.ResumeClient.Attach(source) : new Client(source);
            Invoke(() =>
            {
                var wasReconnecting = reconnecting;
                handshake = null;
                IsConnecting = false;
                reconnecting = false;
                Id = result.Id;
                Key = result.Key;
                sessionToken = string.IsNullOrEmpty(result.SessionToken) ? null : result.SessionToken;
                Client = client;
                var now = Time.realtimeSinceStartup;
                lastPongAt = now;
                pongDeadline = 0f;
                SendPing(now);

                OnConnectResult?.Invoke(result);
                if (resumed)
                {
                    OnReconnected?.Invoke(true);
                }
                else
                {
                    if (wasReconnecting)
                    {
                        OnReconnected?.Invoke(false);
                    }

                    // Phiên mới bắt đầu lại từ AuthState.
                    UserId = 0;
                    ResetCharacterState(false);
                    OnReady?.Invoke(client);
                }

                SyncLanguage();
            });
        }

        internal void HandshakeDisconnected(HandshakeClient source)
        {
            Invoke(() =>
            {
                if (handshake != source)
                {
                    return;
                }

                handshake = null;
                IsConnecting = false;
                if (!reconnecting)
                {
                    OnDisconnected?.Invoke();
                }
            });
        }

        internal void ClientDisconnected(Client source)
        {
            Invoke(() =>
            {
                if (Client != source)
                {
                    return;
                }

                if (disconnectRequested || !isActive || sessionToken == null)
                {
                    Client = null;
                    sessionToken = null;
                    OnDisconnected?.Invoke();
                    return;
                }

                // Mất kết nối ngoài ý muốn: giữ Client (state, handler) và thử vào lại phiên cũ.
                BeginReconnect();
            });
        }

        /// <summary>Đăng nhập. false nếu chưa kết nối xong, không ở bước đăng nhập, hoặc đang chờ request trước.</summary>
        public bool Login(string username, string password)
        {
            return IsReady && Client.State is AuthState auth && auth.Login(username, password);
        }

        /// <summary>Đăng ký tài khoản mới, thành công là đăng nhập luôn.</summary>
        public bool Register(string username, string password)
        {
            return IsReady && Client.State is AuthState auth && auth.Register(username, password);
        }

        internal void RaiseAuthResult(AuthResult result)
        {
            if (result.Success)
            {
                UserId = result.UserId;
            }

            OnAuthResult?.Invoke(result);
        }

        internal void RaiseChangeLanguageResult(ChangeLanguageResult result)
        {
            OnChangeLanguageResult?.Invoke(result);
        }
    }
}
