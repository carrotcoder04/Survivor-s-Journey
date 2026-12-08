using System.Collections.Generic;
using System.IO;
using Gameplay;
using Localizations;
using Services;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Network.Editor
{
    /// <summary>
    /// Menu: Tools > Network > Setup Services &amp; Boot/Auth Scenes
    /// Tạo (hoặc cập nhật) các asset GameServices, NetworkManager, ServerEnvironment, LanguageManager, Language,
    /// dựng scene Boot (kết nối) và Auth (đăng nhập, đăng ký, tạo nhân vật), đặt chúng đầu tiên trong Build Settings.
    /// Chạy lại nhiều lần được: asset có sẵn chỉ được bổ sung key còn thiếu (kể cả sau khi tải lại bản dịch
    /// từ Google Sheet), riêng hai scene được dựng lại.
    /// </summary>
    public static class NetworkServicesSetup
    {
        private const string ServicesFolder = "Assets/Resources/Services";
        private const string LocalizationsFolder = "Assets/Resources/Localizations";
        private const string GameServicesPath = ServicesFolder + "/GameServices.asset";
        private const string NetworkManagerPath = ServicesFolder + "/NetworkManager.asset";
        private const string DevEnvironmentPath = ServicesFolder + "/ServerEnvironment_Dev.asset";
        private const string ReleaseEnvironmentPath = ServicesFolder + "/ServerEnvironment_Release.asset";
        private const string LanguageManagerPath = LocalizationsFolder + "/LanguageManager.asset";
        private const string BootScenePath = "Assets/Scenes/Boot.unity";
        private const string AuthScenePath = "Assets/Scenes/Auth.unity";
        // Scene cũ gộp kết nối + đăng nhập, đã tách thành Boot và Auth.
        private const string LegacyLoginScenePath = "Assets/Scenes/Login.unity";
        private const string BackgroundSpritePath = "Assets/Clone/Sprite/LoginBg.asset";
        private static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.6f);
        private static readonly Color BackgroundColor = new Color(0.08f, 0.09f, 0.12f, 1f);
        private const string LanguagePrefsKey = "Survivor.Language";
        // Khớp giới hạn của server (AuthState).
        private const int MaxUsernameLength = 20;
        private const int MaxPasswordLength = 64;
        private const string DefaultHost = "127.0.0.1";
        private const int DefaultPort = 6787;

        private static readonly Dictionary<string, string> Vietnamese = new Dictionary<string, string>
        {
            { TextKeys.LanguageEn, "English" },
            { TextKeys.LanguageVi, "Tiếng Việt" },
            { TextKeys.ConnectConnecting, "Đang kết nối tới server..." },
            { TextKeys.ConnectFailed, "Không kết nối được tới server" },
            { TextKeys.ConnectReconnecting, "Mất kết nối, đang thử lại (lần {0})..." },
            { TextKeys.ConnectLost, "Đã mất kết nối tới server" },
            { TextKeys.ConnectRetry, "Thử lại" },
            { TextKeys.AuthLogin, "Đăng nhập" },
            { TextKeys.AuthRegister, "Đăng ký" },
            { TextKeys.AuthUsername, "Tên đăng nhập" },
            { TextKeys.AuthPassword, "Mật khẩu" },
            { TextKeys.AuthConfirmPassword, "Nhập lại mật khẩu" },
            { TextKeys.AuthPasswordMismatch, "Mật khẩu nhập lại không khớp" },
            { TextKeys.AuthInvalidUsername, "Tên đăng nhập phải dài 4-20 ký tự, chỉ gồm chữ thường, số và dấu _" },
            { TextKeys.AuthInvalidPassword, "Mật khẩu phải dài từ {0} đến {1} ký tự" },
            { TextKeys.AuthRemember, "Ghi nhớ tên đăng nhập" },
            { TextKeys.AuthShowPassword, "Hiện" },
            { TextKeys.AuthHidePassword, "Ẩn" },
            { TextKeys.AuthProcessing, "Đang xử lý..." },
            { TextKeys.BootLoading, "Đang tải..." },
            { TextKeys.CharacterName, "Tên nhân vật" },
            { TextKeys.CharacterCreate, "Tạo nhân vật" },
            { TextKeys.CharacterLoading, "Đang tải nhân vật..." },
            { TextKeys.CharacterInvalidName, "Tên nhân vật phải dài 3-20 ký tự, chỉ gồm chữ (có dấu), số, dấu _ và dấu cách giữa các từ" },
            { TextKeys.CharacterClassTitle, "Chọn hệ" },
            { TextKeys.ClassMage, "Pháp sư" },
            { TextKeys.ClassMarksman, "Xạ thủ" },
            { TextKeys.ClassFighter, "Đấu sĩ" },
            { TextKeys.ClassTank, "Đỡ đòn" },
        };

        private static readonly Dictionary<string, string> English = new Dictionary<string, string>
        {
            { TextKeys.LanguageEn, "English" },
            { TextKeys.LanguageVi, "Tiếng Việt" },
            { TextKeys.ConnectConnecting, "Connecting to server..." },
            { TextKeys.ConnectFailed, "Cannot connect to server" },
            { TextKeys.ConnectReconnecting, "Connection lost, retrying (attempt {0})..." },
            { TextKeys.ConnectLost, "Disconnected from server" },
            { TextKeys.ConnectRetry, "Retry" },
            { TextKeys.AuthLogin, "Log in" },
            { TextKeys.AuthRegister, "Register" },
            { TextKeys.AuthUsername, "Username" },
            { TextKeys.AuthPassword, "Password" },
            { TextKeys.AuthConfirmPassword, "Confirm password" },
            { TextKeys.AuthPasswordMismatch, "Passwords do not match" },
            { TextKeys.AuthInvalidUsername, "Username must be 4-20 characters: lowercase letters, digits and _" },
            { TextKeys.AuthInvalidPassword, "Password must be {0} to {1} characters long" },
            { TextKeys.AuthRemember, "Remember username" },
            { TextKeys.AuthShowPassword, "Show" },
            { TextKeys.AuthHidePassword, "Hide" },
            { TextKeys.AuthProcessing, "Processing..." },
            { TextKeys.BootLoading, "Loading..." },
            { TextKeys.CharacterName, "Character name" },
            { TextKeys.CharacterCreate, "Create character" },
            { TextKeys.CharacterLoading, "Loading character..." },
            { TextKeys.CharacterInvalidName, "Character name must be 3-20 characters: letters (accents allowed), digits, _ and single spaces between words" },
            { TextKeys.CharacterClassTitle, "Choose a class" },
            { TextKeys.ClassMage, "Mage" },
            { TextKeys.ClassMarksman, "Marksman" },
            { TextKeys.ClassFighter, "Fighter" },
            { TextKeys.ClassTank, "Tank" },
        };

        [MenuItem("Tools/Network/Setup Services & Boot/Auth Scenes")]
        public static void Setup()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            EnsureFolder(ServicesFolder);
            EnsureFolder(LocalizationsFolder);

            var vi = CreateLanguage("Vietnamese", "Tiếng Việt", LanguageType.Vietnamese, Vietnamese);
            var en = CreateLanguage("English", "English", LanguageType.English, English);
            var languageManager = CreateLanguageManager(vi, en);

            var dev = CreateEnvironment(DevEnvironmentPath, isDev: true);
            var release = CreateEnvironment(ReleaseEnvironmentPath, isDev: false);
            var networkManager = CreateNetworkManager(dev, release);
            CreateGameServices(languageManager, networkManager);

            AssetDatabase.SaveAssets();
            UiSkin.EnsureImportSettings();
            CreateBootScene();
            CreateAuthScene();
            AddScenesFirst(BootScenePath, AuthScenePath);
            Debug.Log("[NetworkServicesSetup] Xong. Địa chỉ server sửa ở " + DevEnvironmentPath + " / " + ReleaseEnvironmentPath);
        }

        private static Language CreateLanguage(string fileName, string displayName, LanguageType type,
            Dictionary<string, string> texts)
        {
            var language = LoadOrCreate<Language>($"{LocalizationsFolder}/{fileName}.asset");
            var so = new SerializedObject(language);
            so.FindProperty("<Name>k__BackingField").stringValue = displayName;
            so.FindProperty("<Type>k__BackingField").enumValueIndex = (int)type;

            // Chỉ thêm key còn thiếu, không ghi đè câu đã sửa tay.
            var list = so.FindProperty("texts");
            var existing = new HashSet<string>();
            for (int i = 0; i < list.arraySize; i++)
                existing.Add(list.GetArrayElementAtIndex(i).FindPropertyRelative("<Key>k__BackingField").stringValue);

            foreach (var pair in texts)
            {
                if (existing.Contains(pair.Key))
                    continue;

                list.InsertArrayElementAtIndex(list.arraySize);
                var entry = list.GetArrayElementAtIndex(list.arraySize - 1);
                entry.FindPropertyRelative("<Key>k__BackingField").stringValue = pair.Key;
                entry.FindPropertyRelative("<Value>k__BackingField").stringValue = pair.Value;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            return language;
        }

        private static LanguageManager CreateLanguageManager(params Language[] languages)
        {
            var manager = LoadOrCreate<LanguageManager>(LanguageManagerPath);
            var so = new SerializedObject(manager);
            var list = so.FindProperty("<Languages>k__BackingField");
            list.arraySize = languages.Length;
            for (int i = 0; i < languages.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = languages[i];

            so.FindProperty("<CurrentLanguageType>k__BackingField").enumValueIndex = (int)LanguageType.Vietnamese;
            so.FindProperty("languageTypeKey").stringValue = LanguagePrefsKey;
            so.ApplyModifiedPropertiesWithoutUndo();
            return manager;
        }

        private static ServerEnvironment CreateEnvironment(string path, bool isDev)
        {
            var exists = File.Exists(path);
            var environment = LoadOrCreate<ServerEnvironment>(path);
            var so = new SerializedObject(environment);
            so.FindProperty("<IsDev>k__BackingField").boolValue = isDev;
            if (!exists)
            {
                so.FindProperty("<Host>k__BackingField").stringValue = DefaultHost;
                so.FindProperty("<Port>k__BackingField").intValue = DefaultPort;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            return environment;
        }

        private static NetworkManager CreateNetworkManager(ServerEnvironment dev, ServerEnvironment release)
        {
            var manager = LoadOrCreate<NetworkManager>(NetworkManagerPath);
            var so = new SerializedObject(manager);
            so.FindProperty("devEnvironment").objectReferenceValue = dev;
            so.FindProperty("releaseEnvironment").objectReferenceValue = release;
            so.ApplyModifiedPropertiesWithoutUndo();
            return manager;
        }

        private static void CreateGameServices(LanguageManager languageManager, NetworkManager networkManager)
        {
            var services = LoadOrCreate<GameServices>(GameServicesPath);
            var so = new SerializedObject(services);
            so.FindProperty("<LanguageManager>k__BackingField").objectReferenceValue = languageManager;
            so.FindProperty("<NetworkManager>k__BackingField").objectReferenceValue = networkManager;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void CreateBootScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var canvas = CreateCanvas();
            var resources = GetUiResources();
            CreateBackground(canvas);

            var root = CreateColumn("Boot", canvas, resources, new Vector2(900, 560));
            root.GetComponent<Image>().color = Color.clear;
            CreateBanner(root);
            var title = CreateText("Title", root, "Survivor's Journey", 64);
            title.GetComponent<LayoutElement>().preferredHeight = 100;
            var progressFill = CreateProgressBar(root);
            var status = CreateText("Status", root, Vietnamese[TextKeys.ConnectConnecting], 30);
            status.GetComponent<LayoutElement>().preferredHeight = 90;
            var retryButton = CreateButton(root, resources, "RetryButton", Vietnamese[TextKeys.ConnectRetry]);

            var controller = new GameObject("BootController").AddComponent<BootController>();
            var so = new SerializedObject(controller);
            so.FindProperty("progressFill").objectReferenceValue = progressFill;
            so.FindProperty("statusText").objectReferenceValue = status;
            so.FindProperty("retryButton").objectReferenceValue = retryButton;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, BootScenePath);
        }

        private static void CreateAuthScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var canvas = CreateCanvas();
            var resources = GetUiResources();
            CreateBackground(canvas);
            UiSkin.Decoration(canvas, "UI_mailMan", new Vector2(-660, -60), 1.6f);
            UiSkin.Decoration(canvas, "UI_RechargeDeco", new Vector2(660, -40), 3f);

            var root = CreateColumn("Auth", canvas, resources, new Vector2(760, 900));
            // Khung ôm vừa nội dung của từng màn (đăng nhập, đăng ký, tạo nhân vật).
            root.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            CreateTitle(root, "Survivor's Journey", 52, 90);

            var tabs = CreateRow("Tabs", root, 70);
            var loginTab = CreateButton(tabs, resources, "LoginTab", Vietnamese[TextKeys.AuthLogin]);
            var registerTab = CreateButton(tabs, resources, "RegisterTab", Vietnamese[TextKeys.AuthRegister]);

            var loginPanel = CreateColumn("LoginPanel", root, resources, Vector2.zero, withBackground: false);
            var loginUsername = CreateInput(loginPanel, resources, "Username", Vietnamese[TextKeys.AuthUsername], InputField.ContentType.Standard);
            loginUsername.characterLimit = MaxUsernameLength;
            var (loginPassword, loginShow) = CreatePasswordRow(loginPanel, resources, "Password", Vietnamese[TextKeys.AuthPassword]);
            var remember = CreateToggle(loginPanel, resources, "Remember", Vietnamese[TextKeys.AuthRemember]);
            var loginButton = CreateButton(loginPanel, resources, "LoginButton", Vietnamese[TextKeys.AuthLogin]);

            var registerPanel = CreateColumn("RegisterPanel", root, resources, Vector2.zero, withBackground: false);
            var registerUsername = CreateInput(registerPanel, resources, "Username", Vietnamese[TextKeys.AuthUsername], InputField.ContentType.Standard);
            registerUsername.characterLimit = MaxUsernameLength;
            var (registerPassword, registerShow) = CreatePasswordRow(registerPanel, resources, "Password", Vietnamese[TextKeys.AuthPassword]);
            var registerConfirm = CreateInput(registerPanel, resources, "ConfirmPassword", Vietnamese[TextKeys.AuthConfirmPassword], InputField.ContentType.Password);
            registerConfirm.characterLimit = MaxPasswordLength;
            var registerButton = CreateButton(registerPanel, resources, "RegisterButton", Vietnamese[TextKeys.AuthRegister]);
            registerPanel.gameObject.SetActive(false);

            var characterPanel = CreateColumn("CharacterPanel", root, resources, Vector2.zero, withBackground: false);
            var characterTitle = CreateText("Title", characterPanel, Vietnamese[TextKeys.CharacterCreate], 36);
            characterTitle.GetComponent<LayoutElement>().preferredHeight = 60;
            var characterName = CreateInput(characterPanel, resources, "CharacterName", Vietnamese[TextKeys.CharacterName], InputField.ContentType.Standard);
            characterName.characterLimit = 20;
            var classTitle = CreateText("ClassTitle", characterPanel, Vietnamese[TextKeys.CharacterClassTitle], 28);
            classTitle.GetComponent<LayoutElement>().preferredHeight = 40;
            var classRow = CreateRow("Classes", characterPanel, 130);
            // Theo đúng thứ tự enum CharacterClass.
            var classButtons = new[]
            {
                CreateClassButton(classRow, resources, "Mage", Vietnamese[TextKeys.ClassMage], "Icon_QT_Mage"),
                CreateClassButton(classRow, resources, "Marksman", Vietnamese[TextKeys.ClassMarksman], "Icon_QT_Hunter"),
                CreateClassButton(classRow, resources, "Fighter", Vietnamese[TextKeys.ClassFighter], "Icon_QT_Messenger"),
                CreateClassButton(classRow, resources, "Tank", Vietnamese[TextKeys.ClassTank], "Icon_QT_Devil"),
            };
            var createButton = CreateButton(characterPanel, resources, "CreateCharacterButton", Vietnamese[TextKeys.CharacterCreate]);
            characterPanel.gameObject.SetActive(false);

            var status = CreateText("Status", root, string.Empty, 26);
            status.GetComponent<LayoutElement>().preferredHeight = 110;

            var controller = new GameObject("AuthController").AddComponent<AuthController>();
            var so = new SerializedObject(controller);
            so.FindProperty("loginTabButton").objectReferenceValue = loginTab;
            so.FindProperty("registerTabButton").objectReferenceValue = registerTab;
            so.FindProperty("loginPanel").objectReferenceValue = loginPanel.gameObject;
            so.FindProperty("loginUsernameInput").objectReferenceValue = loginUsername;
            so.FindProperty("loginPasswordInput").objectReferenceValue = loginPassword;
            so.FindProperty("loginShowPasswordButton").objectReferenceValue = loginShow;
            so.FindProperty("rememberToggle").objectReferenceValue = remember;
            so.FindProperty("loginButton").objectReferenceValue = loginButton;
            so.FindProperty("registerPanel").objectReferenceValue = registerPanel.gameObject;
            so.FindProperty("registerUsernameInput").objectReferenceValue = registerUsername;
            so.FindProperty("registerPasswordInput").objectReferenceValue = registerPassword;
            so.FindProperty("registerConfirmInput").objectReferenceValue = registerConfirm;
            so.FindProperty("registerShowPasswordButton").objectReferenceValue = registerShow;
            so.FindProperty("registerButton").objectReferenceValue = registerButton;
            so.FindProperty("characterPanel").objectReferenceValue = characterPanel.gameObject;
            so.FindProperty("characterNameInput").objectReferenceValue = characterName;
            so.FindProperty("createCharacterButton").objectReferenceValue = createButton;
            var classButtonsProperty = so.FindProperty("classButtons");
            classButtonsProperty.arraySize = classButtons.Length;
            for (int i = 0; i < classButtons.Length; i++)
                classButtonsProperty.GetArrayElementAtIndex(i).objectReferenceValue = classButtons[i];
            so.FindProperty("tabsRoot").objectReferenceValue = tabs.gameObject;
            so.FindProperty("statusText").objectReferenceValue = status;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, AuthScenePath);
        }

        /// <summary>Đặt các scene lên đầu Build Settings theo thứ tự truyền vào, bỏ scene Login cũ.</summary>
        private static void AddScenesFirst(params string[] paths)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == LegacyLoginScenePath || System.Array.IndexOf(paths, s.path) >= 0);
            for (int i = 0; i < paths.Length; i++)
                scenes.Insert(i, new EditorBuildSettingsScene(paths[i], true));

            EditorBuildSettings.scenes = scenes.ToArray();
        }

        internal static Transform CreateCanvas()
        {
            var eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<StandaloneInputModule>();

            var canvasObject = new GameObject("Canvas");
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f; // Landscape: the height stays 1080 units on every aspect ratio, wider screens get more width.
            canvasObject.AddComponent<GraphicRaycaster>();
            return canvasObject.transform;
        }

        /// <summary>Nền màu phủ toàn màn hình, nằm dưới mọi UI khác.</summary>
        internal static void CreateBackground(Transform canvas)
        {
            var go = new GameObject("Background", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvas, false);
            Stretch((RectTransform)go.transform);
            var image = go.GetComponent<Image>();
            if (!UiSkin.Tiled(image, UiSkin.BackgroundTile, 3f))
                image.color = BackgroundColor;
            go.transform.SetAsFirstSibling();
        }

        /// <summary>Ảnh LoginBg làm banner trên tiêu đề, giữ tỉ lệ ảnh.</summary>
        private static void CreateBanner(Transform parent)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BackgroundSpritePath);
            if (sprite == null)
                return;

            var go = new GameObject("Banner", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            go.GetComponent<LayoutElement>().preferredHeight = 200;
        }

        /// <summary>Thanh tiến trình: Fill co giãn theo anchorMax.x (BootController đặt giá trị 0..1).</summary>
        private static RectTransform CreateProgressBar(Transform parent)
        {
            var bar = new GameObject("ProgressBar", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            bar.transform.SetParent(parent, false);
            bar.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.15f);
            bar.GetComponent<LayoutElement>().preferredHeight = 24;

            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(bar.transform, false);
            fill.GetComponent<Image>().color = new Color(1f, 0.75f, 0.2f);
            var rect = (RectTransform)fill.transform;
            Stretch(rect);
            rect.anchorMax = new Vector2(0f, 1f);
            return rect;
        }

        internal static RectTransform CreateRow(string name, Transform parent, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var element = go.GetComponent<LayoutElement>();
            element.preferredHeight = height;
            // Không cho hàng giãn theo chỗ trống của cột (childForceExpandHeight khiến hàng tự nhận flexible).
            element.flexibleHeight = 0;
            var layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 16;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            return (RectTransform)go.transform;
        }

        /// <summary>Ô mật khẩu kèm nút Hiện/Ẩn bên phải.</summary>
        private static (InputField, Button) CreatePasswordRow(Transform parent, DefaultControls.Resources resources,
            string name, string placeholder)
        {
            var row = CreateRow(name + "Row", parent, 70);
            var input = CreateInput(row, resources, name, placeholder, InputField.ContentType.Password);
            input.characterLimit = MaxPasswordLength;
            input.GetComponent<LayoutElement>().flexibleWidth = 1;
            var show = CreateButton(row, resources, "ShowPassword", Vietnamese[TextKeys.AuthShowPassword]);
            var showLayout = show.GetComponent<LayoutElement>();
            showLayout.preferredWidth = 120;
            showLayout.flexibleWidth = 0;
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            return (input, show);
        }

        private static Toggle CreateToggle(Transform parent, DefaultControls.Resources resources, string name, string label)
        {
            var go = DefaultControls.CreateToggle(resources);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.AddComponent<LayoutElement>().preferredHeight = 40;
            var toggle = go.GetComponent<Toggle>();
            var box = (Image)toggle.targetGraphic;
            if (UiSkin.CheckBox != null)
            {
                box.sprite = UiSkin.CheckBox;
                box.type = Image.Type.Simple;
                var boxRect = box.rectTransform;
                boxRect.sizeDelta = new Vector2(28, 32);
                boxRect.anchoredPosition = new Vector2(14, -16);
                var check = (Image)toggle.graphic;
                check.sprite = UiSkin.CheckMark;
                check.rectTransform.sizeDelta = new Vector2(16, 18);
                ((RectTransform)go.transform.Find("Label")).offsetMin = new Vector2(40, 0);
            }

            var text = go.GetComponentInChildren<Text>();
            text.text = label;
            text.fontSize = 26;
            text.color = UiSkin.TextColor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return toggle;
        }

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        internal static RectTransform CreateColumn(string name, Transform parent, DefaultControls.Resources resources,
            Vector2 size, bool withBackground = true)
        {
            var go = withBackground ? DefaultControls.CreatePanel(resources) : new GameObject(name, typeof(RectTransform));
            go.name = name;
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            if (withBackground)
            {
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = size;
                var image = go.GetComponent<Image>();
                if (!UiSkin.Sliced(image, UiSkin.Panel, UiSkin.PanelScale))
                    image.color = PanelColor;
            }
            else
            {
                go.AddComponent<LayoutElement>();
            }

            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = withBackground ? new RectOffset(40, 40, UiSkin.PanelTopPadding, 40) : new RectOffset(0, 0, 0, 0);
            layout.spacing = 20;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rect;
        }

        internal static Text CreateText(string name, Transform parent, string value, int fontSize)
        {
            var go = DefaultControls.CreateText(GetUiResources());
            go.name = name;
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = Resources.Load<Font>("Fonts/Bitter-Medium"); // the game's one UI font
            text.text = value;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = UiSkin.TextColor;
            go.AddComponent<LayoutElement>();
            return text;
        }

        internal static InputField CreateInput(Transform parent, DefaultControls.Resources resources, string name,
            string placeholder, InputField.ContentType contentType)
        {
            var go = DefaultControls.CreateInputField(resources);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.AddComponent<LayoutElement>().preferredHeight = 70;
            var input = go.GetComponent<InputField>();
            input.contentType = contentType;
            input.characterLimit = 32;
            input.textComponent.fontSize = 30;
            input.textComponent.color = UiSkin.TextColor;
            var placeholderText = (Text)input.placeholder;
            // Chữ căn giữa theo chiều dọc, lùi vào khỏi viền khung.
            foreach (var label in new[] { input.textComponent, placeholderText })
            {
                label.alignment = TextAnchor.MiddleLeft;
                label.rectTransform.offsetMin = new Vector2(18, 6);
                label.rectTransform.offsetMax = new Vector2(-18, -6);
            }

            placeholderText.text = placeholder;
            placeholderText.fontSize = 30;
            placeholderText.color = UiSkin.PlaceholderColor;
            UiSkin.Sliced(go.GetComponent<Image>(), UiSkin.InputFrame, 1.5f);
            return input;
        }

        internal static Button CreateButton(Transform parent, DefaultControls.Resources resources, string name, string label)
        {
            var go = DefaultControls.CreateButton(resources);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.AddComponent<LayoutElement>().preferredHeight = 70;
            var text = go.GetComponentInChildren<Text>();
            text.text = label;
            text.fontSize = 30;
            text.color = UiSkin.TextColor;
            UiSkin.Sliced(go.GetComponent<Image>(), UiSkin.Button);
            return go.GetComponent<Button>();
        }

        /// <summary>Nút chọn hệ: chân dung ở trên, tên hệ ở dưới.</summary>
        private static Button CreateClassButton(Transform parent, DefaultControls.Resources resources, string name,
            string label, string iconName)
        {
            var button = CreateButton(parent, resources, name, label);
            var text = button.GetComponentInChildren<Text>();
            text.fontSize = 24;
            var textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = new Vector2(1f, 0.34f);
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;

            var icon = UiSkin.Icon(button.transform, UiSkin.BigIcon(iconName), 0);
            Object.DestroyImmediate(icon.GetComponent<LayoutElement>());
            var iconRect = icon.rectTransform;
            iconRect.anchorMin = new Vector2(0f, 0.3f);
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(8, 0);
            iconRect.offsetMax = new Vector2(-8, -12);
            return button;
        }

        /// <summary>Tiêu đề đặt trên dải trang trí (hai cánh hai bên).</summary>
        internal static Text CreateTitle(Transform parent, string value, int fontSize, float height)
        {
            var banner = new GameObject("TitleBanner", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            banner.transform.SetParent(parent, false);
            banner.GetComponent<LayoutElement>().preferredHeight = height;
            var image = banner.GetComponent<Image>();
            image.raycastTarget = false;
            if (!UiSkin.Sliced(image, UiSkin.TitleBanner))
                image.enabled = false;

            var title = CreateText("Title", banner.transform, value, fontSize);
            Object.DestroyImmediate(title.GetComponent<LayoutElement>());
            Stretch(title.rectTransform);
            return title;
        }

        internal static DefaultControls.Resources GetUiResources()
        {
            return new DefaultControls.Resources
            {
                standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
                background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
                inputField = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd"),
                knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
                checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd"),
                dropdown = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd"),
                mask = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd"),
            };
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;

            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
