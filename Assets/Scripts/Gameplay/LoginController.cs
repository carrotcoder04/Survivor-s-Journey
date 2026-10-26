using Base;
using Localizations;
using Network.Messages;
using Network.Session;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CharacterInfo = Network.Messages.CharacterInfo;

namespace Gameplay
{
    /// <summary>
    /// Scene Login: kết nối SurvivalsJourneyServer, đăng nhập / đăng ký, tạo nhân vật nếu chưa có,
    /// vào game rồi chuyển sang Home. UI được dựng bởi menu Tools > Network > Setup Services & Login Scene.
    /// </summary>
    public class LoginController : BaseBehaviour
    {
        [SerializeField] private GameObject authPanel;
        [SerializeField] private InputField usernameInput;
        [SerializeField] private InputField passwordInput;
        [SerializeField] private Button loginButton;
        [SerializeField] private Button registerButton;

        [SerializeField] private GameObject characterPanel;
        [SerializeField] private InputField characterNameInput;
        [SerializeField] private Button createCharacterButton;

        [SerializeField] private Text statusText;
        [SerializeField] private Button retryButton;
        [SerializeField] private string homeSceneName = "Home";

        private bool _isLoadingScene;

        private void Awake()
        {
            loginButton.onClick.AddListener(Login);
            registerButton.onClick.AddListener(Register);
            createCharacterButton.onClick.AddListener(CreateCharacter);
            retryButton.onClick.AddListener(Retry);
        }

        // Đăng ký event trong Start chứ không phải OnEnable: GameServicesRunner (chạy Start trước nhờ
        // DefaultExecutionOrder) khởi tạo NetworkManager và xoá mọi event cũ lúc đó.
        private void Start()
        {
            var network = NetworkManager;
            network.OnConnectResult += HandleConnectResult;
            network.OnReady += HandleReady;
            network.OnDisconnected += HandleDisconnected;
            network.OnReconnecting += HandleReconnecting;
            network.OnAuthResult += HandleAuthResult;
            network.OnCharacterInfo += HandleCharacterInfo;
            network.OnCreateCharacterResult += HandleCreateCharacterResult;
            network.OnEnterGameResult += HandleEnterGameResult;

            if (network.IsReady)
            {
                // Quay lại scene Login khi đã kết nối (ví dụ đăng xuất): đi tiếp theo state hiện tại.
                if (network.UserId != 0)
                    RequestCharacter();
                else
                    ShowAuth();
                return;
            }

            ShowStatusOnly(GetText(TextKeys.ConnectConnecting), showRetry: false);
            if (!network.IsConnecting && !network.IsReconnecting)
                _ = network.Connect();
        }

        private void OnDestroy()
        {
            var network = NetworkManager;
            if (network == null)
                return;

            network.OnConnectResult -= HandleConnectResult;
            network.OnReady -= HandleReady;
            network.OnDisconnected -= HandleDisconnected;
            network.OnReconnecting -= HandleReconnecting;
            network.OnAuthResult -= HandleAuthResult;
            network.OnCharacterInfo -= HandleCharacterInfo;
            network.OnCreateCharacterResult -= HandleCreateCharacterResult;
            network.OnEnterGameResult -= HandleEnterGameResult;
        }

        private void Login()
        {
            if (NetworkManager.Login(usernameInput.text, passwordInput.text))
                SetInteractable(false);
        }

        private void Register()
        {
            if (NetworkManager.Register(usernameInput.text, passwordInput.text))
                SetInteractable(false);
        }

        private void CreateCharacter()
        {
            if (NetworkManager.CreateCharacter(characterNameInput.text))
                SetInteractable(false);
        }

        private void Retry()
        {
            ShowStatusOnly(GetText(TextKeys.ConnectConnecting), showRetry: false);
            _ = NetworkManager.Connect();
        }

        private void HandleConnectResult(ConnectResult result)
        {
            if (!result.Success)
                ShowStatusOnly(JoinMessages(result), showRetry: true);
        }

        private void HandleReady(Client client)
        {
            ShowAuth();
        }

        private void HandleDisconnected()
        {
            ShowStatusOnly(GetText(TextKeys.ConnectLost), showRetry: true);
        }

        private void HandleReconnecting(int attempt)
        {
            SetStatus(GetText(TextKeys.ConnectReconnecting, attempt));
        }

        private void HandleAuthResult(AuthResult result)
        {
            SetStatus(JoinMessages(result));
            if (!result.Success)
            {
                SetInteractable(true);
                return;
            }

            RequestCharacter();
        }

        private void RequestCharacter()
        {
            authPanel.SetActive(false);
            characterPanel.SetActive(false);
            retryButton.gameObject.SetActive(false);
            SetStatus(GetText(TextKeys.CharacterLoading));
            NetworkManager.GetCharacter();
        }

        private void HandleCharacterInfo(CharacterInfo info)
        {
            if (info.Character != null)
            {
                NetworkManager.EnterGame();
                return;
            }

            authPanel.SetActive(false);
            characterPanel.SetActive(true);
            retryButton.gameObject.SetActive(false);
            SetStatus(string.Empty);
            SetInteractable(true);
        }

        private void HandleCreateCharacterResult(CreateCharacterResult result)
        {
            SetStatus(JoinMessages(result));
            if (!result.Success)
            {
                SetInteractable(true);
                return;
            }

            NetworkManager.EnterGame();
        }

        private void HandleEnterGameResult(Result result)
        {
            if (!result.Success)
            {
                SetStatus(JoinMessages(result));
                SetInteractable(true);
                return;
            }

            if (_isLoadingScene)
                return;

            _isLoadingScene = true;
            SceneManager.LoadScene(homeSceneName);
        }

        private void ShowAuth()
        {
            authPanel.SetActive(true);
            characterPanel.SetActive(false);
            retryButton.gameObject.SetActive(false);
            SetStatus(string.Empty);
            SetInteractable(true);
        }

        private void ShowStatusOnly(string message, bool showRetry)
        {
            authPanel.SetActive(false);
            characterPanel.SetActive(false);
            retryButton.gameObject.SetActive(showRetry);
            SetStatus(message);
        }

        private void SetInteractable(bool value)
        {
            loginButton.interactable = value;
            registerButton.interactable = value;
            createCharacterButton.interactable = value;
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message;
        }

        private static string GetText(string key, params object[] args)
        {
            var language = CurrentLanguage;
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
