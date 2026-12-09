using Localizations;
using Network;
using UnityEngine;

namespace Services
{
    /// <summary>
    /// Asset gom các service dùng chung. Đặt tại Resources/Services/GameServices.asset,
    /// được nạp tự động trước khi scene đầu tiên load và chạy vòng đời qua GameServicesRunner.
    /// </summary>
    [CreateAssetMenu(fileName = "GameServices", menuName = "Services/GameServices")]
    public class GameServices : ScriptableObject
    {
        private const string ResourcePath = "Services/GameServices";

        [field: SerializeField] public LanguageManager LanguageManager { get; private set; }
        [field: SerializeField] public NetworkManager NetworkManager { get; private set; }

        private static GameServices instance;
        public static GameServices Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Resources.Load<GameServices>(ResourcePath);
                    if (instance == null)
                    {
                        Debug.LogError($"Không tìm thấy GameServices tại Resources/{ResourcePath}");
                    }
                }

                return instance;
            }
        }

        public bool IsInitialized { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            // Mobile defaults to 30 FPS: run at the screen's full refresh rate (90/120 Hz phones too), never below 60. Headless servers keep their own pace.
            if (!Application.isBatchMode)
                Application.targetFrameRate = Mathf.Max(60, Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value));

            instance = null;
            var services = Instance;
            if (services == null)
            {
                return;
            }

            var go = new GameObject(nameof(GameServicesRunner));
            DontDestroyOnLoad(go);
            go.AddComponent<GameServicesRunner>().Bind(services);
        }

        internal void Initialize()
        {
            if (IsInitialized)
            {
                return;
            }

            IsInitialized = true;
            LanguageManager.EnsureInit();
            NetworkManager.Initialize(LanguageManager);
        }

        internal void Tick()
        {
            NetworkManager.Tick();
        }

        internal void ApplicationPause(bool paused)
        {
            if (IsInitialized)
            {
                NetworkManager.ApplicationPause(paused);
            }
        }

        internal void Shutdown()
        {
            if (!IsInitialized)
            {
                return;
            }

            IsInitialized = false;
            NetworkManager.Shutdown();
        }
    }
}
