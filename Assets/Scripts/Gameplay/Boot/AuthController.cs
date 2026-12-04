using System.Text.RegularExpressions;
using Base;
using Data.Models;
using Localizations;
using Network.Messages;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CharacterInfo = Network.Messages.CharacterInfo;

namespace Gameplay
{
    /// <summary>
    /// Scene Auth: tab đăng nhập / đăng ký bằng tên + mật khẩu, tạo nhân vật nếu tài khoản chưa có,
    /// vào game rồi chuyển sang Home. Kết nối đã được scene Boot mở sẵn; mất hẳn phiên thì quay về Boot.
    /// Client kiểm tra input theo đúng luật của server để báo lỗi ngay, server vẫn kiểm tra lại.
    /// UI được dựng bởi menu Tools > Network > Setup Services & Boot/Auth Scenes.
    /// </summary>
    public class AuthController : BaseBehaviour
    {
        // Phải khớp AuthState / CharacterState bên server.
        private const int MinPasswordLength = 6;
        private const int MaxPasswordLength = 64;
        private static readonly Regex UsernamePattern = new Regex("^[a-z0-9_]{4,20}$");
        private static readonly Regex CharacterNamePattern = new Regex(@"^[\p{L}\p{N}_]+(?: [\p{L}\p{N}_]+)*$");
        private static readonly Regex Whitespace = new Regex(@"\s+");
        private const int MinCharacterNameLength = 3;
        private const int MaxCharacterNameLength = 20;

        private const string UsernamePrefsKey = "Survivor.Auth.Username";
        private const string RememberPrefsKey = "Survivor.Auth.Remember";

        [Header("Tabs")]
        [SerializeField] private Button loginTabButton;
        [SerializeField] private Button registerTabButton;
        [SerializeField] private Color activeTabColor = new Color(1f, 0.75f, 0.2f);
        [SerializeField] private Color inactiveTabColor = new Color(0.35f, 0.35f, 0.35f);

        [Header("Login")]
        [SerializeField] private GameObject loginPanel;
        [SerializeField] private InputField loginUsernameInput;
        [SerializeField] private InputField loginPasswordInput;
        [SerializeField] private Button loginShowPasswordButton;
        [SerializeField] private Toggle rememberToggle;
        [SerializeField] private Button loginButton;

        [Header("Register")]
        [SerializeField] private GameObject registerPanel;
        [SerializeField] private InputField registerUsernameInput;
        [SerializeField] private InputField registerPasswordInput;
        [SerializeField] private InputField registerConfirmInput;
        [SerializeField] private Button registerShowPasswordButton;
        [SerializeField] private Button registerButton;

        [Header("Character")]
        [SerializeField] private GameObject characterPanel;
        [SerializeField] private InputField characterNameInput;
        [Tooltip("Mỗi nút một hệ, theo đúng thứ tự enum CharacterClass.")]
        [SerializeField] private Button[] classButtons;
        [SerializeField] private Button createCharacterButton;

        [Header("Common")]
        [SerializeField] private GameObject tabsRoot;
        [SerializeField] private Text statusText;
        [SerializeField] private string homeSceneName = "Home";
        [SerializeField] private string bootSceneName = "Boot";

        private bool busy;
        private CharacterClass selectedClass;
        private bool passwordVisible;
        private bool isLoadingScene;
        private bool subscribed;
        private bool languageSubscribed;

        private enum View
        {
            Login,
            Register,
            Character,
            Waiting,
        }

        private View view;

        private void Awake()
        {
            loginTabButton.onClick.AddListener(() => ShowView(View.Login));
            registerTabButton.onClick.AddListener(() => ShowView(View.Register));
            loginShowPasswordButton.onClick.AddListener(TogglePasswordVisible);
            registerShowPasswordButton.onClick.AddListener(TogglePasswordVisible);
            loginButton.onClick.AddListener(Login);
            registerButton.onClick.AddListener(Register);
            createCharacterButton.onClick.AddListener(CreateCharacter);
            for (int i = 0; i < classButtons.Length; i++)
            {
                var characterClass = (CharacterClass)i;
                classButtons[i].onClick.AddListener(() => SelectClass(characterClass));
            }

            SelectClass(CharacterClass.Mage);

            var remember = PlayerPrefs.GetInt(RememberPrefsKey, 1) == 1;
            rememberToggle.isOn = remember;
            loginUsernameInput.text = remember ? PlayerPrefs.GetString(UsernamePrefsKey, string.Empty) : string.Empty;
            ApplyPasswordVisible();
            SetupLanguagePicker();
        }

        /// <summary>Nút "Ngôn ngữ" ở góc trên bên phải màn đăng nhập.</summary>
        private void SetupLanguagePicker()
        {
            var canvas = statusText != null ? statusText.canvas : null;
            if (canvas == null || GameServices == null)
                return;

            var root = (RectTransform)canvas.rootCanvas.transform;
            var picker = Gameplay.UI.LanguagePicker.Create(root, statusText.font);
            Gameplay.UI.LanguagePicker.CreateOpenButton(root, statusText.font, picker, new Vector2(-30f, -30f));
            LanguageManager.OnLanguageChanged += HandleLanguageChanged;
            languageSubscribed = true;
        }

        private void HandleLanguageChanged(Language language)
        {
            // Nhãn Hiện/Ẩn mật khẩu do code đặt, cần đặt lại theo ngôn ngữ mới.
            ApplyPasswordVisible();
        }

        // Đăng ký event trong Start, cùng lý do với BootController.
        private void Start()
        {
            var network = NetworkManager;
            if (network == null || !network.IsReady)
            {
                // Mở thẳng scene Auth trong Editor hoặc chưa kết nối: đi qua Boot để kết nối trước.
                LoadScene(bootSceneName);
                return;
            }

            network.OnDisconnected += HandleDisconnected;
            network.OnReconnecting += HandleReconnecting;
            network.OnReconnected += HandleReconnected;
            network.OnAuthResult += HandleAuthResult;
            network.OnCharacterInfo += HandleCharacterInfo;
            network.OnCreateCharacterResult += HandleCreateCharacterResult;
            network.OnEnterGameResult += HandleEnterGameResult;
            subscribed = true;

            if (network.UserId != 0)
            {
                // Quay lại Auth khi đã đăng nhập (ví dụ từ Home): đi tiếp theo state hiện tại.
                RequestCharacter();
                return;
            }

            ShowView(View.Login);
            SetStatus(string.Empty);
        }

        private void OnDestroy()
        {
            if (languageSubscribed && GameServices != null)
            {
                LanguageManager.OnLanguageChanged -= HandleLanguageChanged;
                languageSubscribed = false;
            }

            if (!subscribed)
                return;

            var network = NetworkManager;
            network.OnDisconnected -= HandleDisconnected;
            network.OnReconnecting -= HandleReconnecting;
            network.OnReconnected -= HandleReconnected;
            network.OnAuthResult -= HandleAuthResult;
            network.OnCharacterInfo -= HandleCharacterInfo;
            network.OnCreateCharacterResult -= HandleCreateCharacterResult;
            network.OnEnterGameResult -= HandleEnterGameResult;
        }

        private void Update()
        {
            if (busy || !(Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
                return;

            switch (view)
            {
                case View.Login:
                    Login();
                    break;
                case View.Register:
                    Register();
                    break;
                case View.Character:
                    CreateCharacter();
                    break;
            }
        }

        private void Login()
        {
            var username = NormalizeUsername(loginUsernameInput.text);
            var password = loginPasswordInput.text;
            if (!ValidateCredentials(username, password))
                return;

            if (NetworkManager.Login(username, password))
                BeginRequest();
        }

        private void Register()
        {
            var username = NormalizeUsername(registerUsernameInput.text);
            var password = registerPasswordInput.text;
            if (!ValidateCredentials(username, password))
                return;

            if (password != registerConfirmInput.text)
            {
                SetStatus(GetText(TextKeys.AuthPasswordMismatch));
                return;
            }

            if (NetworkManager.Register(username, password))
                BeginRequest();
        }

        private void CreateCharacter()
        {
            // Giống server: chuẩn hoá Unicode, bỏ dấu cách thừa; tên có thể là tiếng Việt có dấu và có dấu cách giữa các từ.
            var name = Whitespace.Replace(characterNameInput.text.Normalize(System.Text.NormalizationForm.FormC).Trim(), " ");
            if (name.Length < MinCharacterNameLength || name.Length > MaxCharacterNameLength
                || !CharacterNamePattern.IsMatch(name))
            {
                SetStatus(GetText(TextKeys.CharacterInvalidName));
                return;
            }

            if (NetworkManager.CreateCharacter(name, selectedClass))
                BeginRequest();
        }

        private void SelectClass(CharacterClass characterClass)
        {
            selectedClass = characterClass;
            for (int i = 0; i < classButtons.Length; i++)
                SetTabColor(classButtons[i], i == (int)characterClass);
        }

        private bool ValidateCredentials(string username, string password)
        {
            if (!UsernamePattern.IsMatch(username))
            {
                SetStatus(GetText(TextKeys.AuthInvalidUsername));
                return false;
            }

            if (password.Length < MinPasswordLength || password.Length > MaxPasswordLength)
            {
                SetStatus(GetText(TextKeys.AuthInvalidPassword, MinPasswordLength, MaxPasswordLength));
                return false;
            }

            return true;
        }

        /// <summary>Server lưu tên đăng nhập chữ thường, client làm giống để kiểm tra và ghi nhớ đúng.</summary>
        private static string NormalizeUsername(string value)
        {
            return (value ?? string.Empty).Trim().ToLowerInvariant();
        }

        private void HandleAuthResult(AuthResult result)
        {
            if (!result.Success)
            {
                EndRequest();
                SetStatus(JoinMessages(result));
                return;
            }

            SaveRememberedUsername(result.Username);
            RequestCharacter();
        }

        private void SaveRememberedUsername(string username)
        {
            var remember = rememberToggle.isOn;
            PlayerPrefs.SetInt(RememberPrefsKey, remember ? 1 : 0);
            if (remember)
                PlayerPrefs.SetString(UsernamePrefsKey, username);
            else
                PlayerPrefs.DeleteKey(UsernamePrefsKey);

            PlayerPrefs.Save();
        }

        private void RequestCharacter()
        {
            ShowView(View.Waiting);
            SetStatus(GetText(TextKeys.CharacterLoading));
            busy = true;
            NetworkManager.GetCharacter();
        }

        private void HandleCharacterInfo(CharacterInfo info)
        {
            if (info.Character != null)
            {
                NetworkManager.EnterGame();
                return;
            }

            EndRequest();
            ShowView(View.Character);
            SetStatus(string.Empty);
        }

        private void HandleCreateCharacterResult(CreateCharacterResult result)
        {
            if (!result.Success)
            {
                EndRequest();
                SetStatus(JoinMessages(result));
                return;
            }

            SetStatus(JoinMessages(result));
            NetworkManager.EnterGame();
        }

        private void HandleEnterGameResult(Result result)
        {
            if (!result.Success)
            {
                EndRequest();
                if (NetworkManager.MyCharacter == null)
                    ShowView(View.Character);

                SetStatus(JoinMessages(result));
                return;
            }

            LoadScene(homeSceneName);
        }

        private void HandleReconnecting(int attempt)
        {
            SetStatus(GetText(TextKeys.ConnectReconnecting, attempt));
        }

        private void HandleReconnected(bool resumed)
        {
            if (resumed)
            {
                SetStatus(string.Empty);
                return;
            }

            // Server không còn giữ phiên: phải đăng nhập lại từ đầu.
            EndRequest();
            ShowView(View.Login);
            SetStatus(GetText(TextKeys.ConnectLost));
        }

        private void HandleDisconnected()
        {
            LoadScene(bootSceneName);
        }

        private void BeginRequest()
        {
            busy = true;
            SetInteractable(false);
            SetStatus(GetText(TextKeys.AuthProcessing));
        }

        private void EndRequest()
        {
            busy = false;
            SetInteractable(true);
        }

        private void ShowView(View next)
        {
            view = next;
            var isAuth = next == View.Login || next == View.Register;
            tabsRoot.SetActive(isAuth);
            loginPanel.SetActive(next == View.Login);
            registerPanel.SetActive(next == View.Register);
            characterPanel.SetActive(next == View.Character);
            SetTabColor(loginTabButton, next == View.Login);
            SetTabColor(registerTabButton, next == View.Register);
            if (isAuth)
                SetStatus(string.Empty);
        }

        private void SetTabColor(Button tab, bool active)
        {
            if (tab.targetGraphic != null)
                tab.targetGraphic.color = active ? activeTabColor : inactiveTabColor;
        }

        private void TogglePasswordVisible()
        {
            passwordVisible = !passwordVisible;
            ApplyPasswordVisible();
        }

        private void ApplyPasswordVisible()
        {
            var type = passwordVisible ? InputField.ContentType.Standard : InputField.ContentType.Password;
            foreach (var input in new[] { loginPasswordInput, registerPasswordInput, registerConfirmInput })
            {
                input.contentType = type;
                input.ForceLabelUpdate();
            }

            var label = GetText(passwordVisible ? TextKeys.AuthHidePassword : TextKeys.AuthShowPassword);
            SetButtonLabel(loginShowPasswordButton, label);
            SetButtonLabel(registerShowPasswordButton, label);
        }

        private static void SetButtonLabel(Button button, string label)
        {
            var text = button.GetComponentInChildren<Text>();
            if (text != null)
                text.text = label;
        }

        private void SetInteractable(bool value)
        {
            loginTabButton.interactable = value;
            registerTabButton.interactable = value;
            loginButton.interactable = value;
            registerButton.interactable = value;
            createCharacterButton.interactable = value;
            foreach (var button in classButtons)
                button.interactable = value;
        }

        private void LoadScene(string sceneName)
        {
            if (isLoadingScene)
                return;

            isLoadingScene = true;
            SceneManager.LoadScene(sceneName);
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
