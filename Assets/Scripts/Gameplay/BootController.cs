using Base;
using Localizations;
using Network.Messages;
using Network.Photon;
using Network.Session;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// Scene khởi đầu: chờ GameServices khởi tạo, kết nối SurvivalsJourneyServer rồi chuyển sang scene Auth.
    /// Kết nối lỗi thì hiện thông báo và nút Thử lại. Mất hẳn phiên ở các scene sau cũng quay về đây.
    /// UI được dựng bởi menu Tools > Network > Setup Services & Boot/Auth Scenes.
    /// </summary>
    public class BootController : BaseBehaviour
    {
        // Phần thanh tiến trình dành cho bước kết nối; phần còn lại là load scene Auth.
        private const float ConnectProgress = 0.8f;

        [SerializeField] private RectTransform progressFill;
        [SerializeField] private Text statusText;
        [SerializeField] private Button retryButton;
        [SerializeField] private string authSceneName = "Auth";
        [Tooltip("Dedicated Server không đăng nhập tài khoản: vào thẳng Home rồi chờ backend giao phòng.")]
        [SerializeField] private string dedicatedServerSceneName = "Home";
        [Tooltip("Tốc độ thanh tiến trình chạy tới mục tiêu (phần/giây).")]
        [SerializeField, Min(0.1f)] private float progressSpeed = 1.5f;

        private float displayedProgress;
        private float targetProgress;
        private AsyncOperation sceneLoad;
        private bool subscribed;

        private void Awake()
        {
            retryButton.onClick.AddListener(Retry);
            retryButton.gameObject.SetActive(false);
            SetProgress(0f);
        }

        // Đăng ký event trong Start: GameServicesRunner (DefaultExecutionOrder -1000) khởi tạo NetworkManager
        // và xoá event cũ trong Start của nó, chạy trước Start của scene.
        private void Start()
        {
            if (GameServices == null || NetworkManager == null)
            {
                SetStatus("Thiếu Resources/Services/GameServices.asset. Chạy menu Tools > Network > Setup Services & Boot/Auth Scenes.");
                return;
            }

            var network = NetworkManager;
            network.OnConnectResult += HandleConnectResult;
            network.OnReady += HandleReady;
            network.OnDisconnected += HandleDisconnected;
            network.OnReconnecting += HandleReconnecting;
            subscribed = true;

            if (network.IsReady)
            {
                LoadAuth();
                return;
            }

            BeginConnect(force: false);
        }

        private void OnDestroy()
        {
            if (!subscribed)
                return;

            var network = NetworkManager;
            network.OnConnectResult -= HandleConnectResult;
            network.OnReady -= HandleReady;
            network.OnDisconnected -= HandleDisconnected;
            network.OnReconnecting -= HandleReconnecting;
        }

        private void Update()
        {
            if (sceneLoad != null)
            {
                // allowSceneActivation mặc định true nên progress dừng ở 0.9 rồi chuyển scene.
                targetProgress = Mathf.Lerp(ConnectProgress, 1f, Mathf.Clamp01(sceneLoad.progress / 0.9f));
            }

            displayedProgress = Mathf.MoveTowards(displayedProgress, targetProgress, progressSpeed * Time.unscaledDeltaTime);
            SetProgress(displayedProgress);
        }

        private void BeginConnect(bool force)
        {
            retryButton.gameObject.SetActive(false);
            targetProgress = ConnectProgress * 0.9f;
            SetStatus(GetText(TextKeys.ConnectConnecting));

            var network = NetworkManager;
            if (force || (!network.IsConnecting && !network.IsReconnecting))
                _ = network.Connect();
        }

        private void Retry()
        {
            BeginConnect(force: true);
        }

        private void HandleConnectResult(ConnectResult result)
        {
            if (!result.Success)
                ShowError(JoinMessages(result));
        }

        private void HandleReady(Client client)
        {
            LoadAuth();
        }

        private void HandleDisconnected()
        {
            if (sceneLoad == null)
                ShowError(GetText(TextKeys.ConnectLost));
        }

        private void HandleReconnecting(int attempt)
        {
            SetStatus(GetText(TextKeys.ConnectReconnecting, attempt));
        }

        private void ShowError(string message)
        {
            targetProgress = 0f;
            SetStatus(message);
            retryButton.gameObject.SetActive(true);
        }

        private void LoadAuth()
        {
            if (sceneLoad != null)
                return;

            retryButton.gameObject.SetActive(false);
            SetStatus(GetText(TextKeys.BootLoading));
            sceneLoad = SceneManager.LoadSceneAsync(DedicatedServerLaunchOptions.IsDedicatedServerProcess
                ? dedicatedServerSceneName
                : authSceneName);
        }

        private void SetProgress(float value)
        {
            if (progressFill != null)
                progressFill.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message;
        }

        private static string GetText(string key, params object[] args)
        {
            var language = GameServices != null ? CurrentLanguage : null;
            if (language == null)
                return key;

            return args.Length == 0 ? language.GetText(key) : language.GetText(key, args);
        }

        private static string JoinMessages(Result result)
        {
            return result.Messages != null ? string.Join("\n", result.Messages) : string.Empty;
        }
    }
}
