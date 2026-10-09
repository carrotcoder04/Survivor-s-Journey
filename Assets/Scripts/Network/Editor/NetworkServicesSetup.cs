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
    /// Menu: Tools > Network > Setup Services &amp; Login Scene
    /// Tạo (hoặc cập nhật) các asset GameServices, NetworkManager, ServerEnvironment, LanguageManager, Language,
    /// dựng scene Login và đặt nó đầu tiên trong Build Settings. Chạy lại nhiều lần được: asset có sẵn chỉ được bổ sung,
    /// riêng scene Login được dựng lại.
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
        private const string LoginScenePath = "Assets/Scenes/Login.unity";
        private const string LanguagePrefsKey = "Survivor.Language";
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
            { TextKeys.CharacterName, "Tên nhân vật" },
            { TextKeys.CharacterCreate, "Tạo nhân vật" },
            { TextKeys.CharacterLoading, "Đang tải nhân vật..." },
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
            { TextKeys.CharacterName, "Character name" },
            { TextKeys.CharacterCreate, "Create character" },
            { TextKeys.CharacterLoading, "Loading character..." },
        };

        [MenuItem("Tools/Network/Setup Services & Login Scene")]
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
            CreateLoginScene();
            AddLoginSceneFirst();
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

        private static void CreateLoginScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<StandaloneInputModule>();

            var canvasObject = new GameObject("Canvas");
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();

            var resources = GetUiResources();
            var root = CreateColumn("Login", canvasObject.transform, resources, new Vector2(640, 720));

            var title = CreateText("Title", root, "Survivor's Journey", 56);
            title.GetComponent<LayoutElement>().preferredHeight = 100;

            var authPanel = CreateColumn("AuthPanel", root, resources, Vector2.zero, withBackground: false);
            var username = CreateInput(authPanel, resources, TextKeys.AuthUsername, Vietnamese[TextKeys.AuthUsername], InputField.ContentType.Standard);
            var password = CreateInput(authPanel, resources, TextKeys.AuthPassword, Vietnamese[TextKeys.AuthPassword], InputField.ContentType.Password);
            var loginButton = CreateButton(authPanel, resources, "LoginButton", Vietnamese[TextKeys.AuthLogin]);
            var registerButton = CreateButton(authPanel, resources, "RegisterButton", Vietnamese[TextKeys.AuthRegister]);

            var characterPanel = CreateColumn("CharacterPanel", root, resources, Vector2.zero, withBackground: false);
            var characterName = CreateInput(characterPanel, resources, TextKeys.CharacterName, Vietnamese[TextKeys.CharacterName], InputField.ContentType.Standard);
            var createButton = CreateButton(characterPanel, resources, "CreateCharacterButton", Vietnamese[TextKeys.CharacterCreate]);
            characterPanel.gameObject.SetActive(false);

            var status = CreateText("Status", root, string.Empty, 28);
            status.GetComponent<LayoutElement>().preferredHeight = 120;
            var retryButton = CreateButton(root, resources, "RetryButton", Vietnamese[TextKeys.ConnectRetry]);
            retryButton.gameObject.SetActive(false);

            var controller = new GameObject("LoginController").AddComponent<LoginController>();
            var so = new SerializedObject(controller);
            so.FindProperty("authPanel").objectReferenceValue = authPanel.gameObject;
            so.FindProperty("usernameInput").objectReferenceValue = username;
            so.FindProperty("passwordInput").objectReferenceValue = password;
            so.FindProperty("loginButton").objectReferenceValue = loginButton;
            so.FindProperty("registerButton").objectReferenceValue = registerButton;
            so.FindProperty("characterPanel").objectReferenceValue = characterPanel.gameObject;
            so.FindProperty("characterNameInput").objectReferenceValue = characterName;
            so.FindProperty("createCharacterButton").objectReferenceValue = createButton;
            so.FindProperty("statusText").objectReferenceValue = status;
            so.FindProperty("retryButton").objectReferenceValue = retryButton;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, LoginScenePath);
        }

        private static void AddLoginSceneFirst()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == LoginScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(LoginScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static RectTransform CreateColumn(string name, Transform parent, DefaultControls.Resources resources,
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
                go.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
            }
            else
            {
                go.AddComponent<LayoutElement>();
            }

            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = withBackground ? new RectOffset(40, 40, 40, 40) : new RectOffset(0, 0, 0, 0);
            layout.spacing = 20;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rect;
        }

        private static Text CreateText(string name, Transform parent, string value, int fontSize)
        {
            var go = DefaultControls.CreateText(GetUiResources());
            go.name = name;
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.text = value;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            go.AddComponent<LayoutElement>();
            return text;
        }

        private static InputField CreateInput(Transform parent, DefaultControls.Resources resources, string name,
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
            var placeholderText = (Text)input.placeholder;
            placeholderText.text = placeholder;
            placeholderText.fontSize = 30;
            return input;
        }

        private static Button CreateButton(Transform parent, DefaultControls.Resources resources, string name, string label)
        {
            var go = DefaultControls.CreateButton(resources);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.AddComponent<LayoutElement>().preferredHeight = 70;
            var text = go.GetComponentInChildren<Text>();
            text.text = label;
            text.fontSize = 30;
            return go.GetComponent<Button>();
        }

        private static DefaultControls.Resources GetUiResources()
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
