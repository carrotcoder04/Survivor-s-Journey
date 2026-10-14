using Fusion;
using Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Network.Photon
{
    /// <summary>
    /// Kết nối Photon Fusion (Shared Mode) và spawn Player cho client hiện tại.
    /// </summary>
    public class Launcher : SimulationBehaviour, IPlayerJoined, IPlayerLeft
    {

        [SerializeField] private NetworkObject playerPrefab;
        [SerializeField] private string roomName;
        [SerializeField] private float spawnRadius = 3f;

        [SerializeField] private NetworkRunner runner;

        private string _status = "Đang kết nối...";
        private GUIStyle _overlayStyle;

        private async void Start()
        {
            roomName = PlayerPrefs.GetString(HomeController.RoomPlayerPrefsKey, string.Empty).Trim().ToUpperInvariant();
            PlayerPrefs.DeleteKey(HomeController.RoomPlayerPrefsKey);
            PlayerPrefs.Save();

            if (string.IsNullOrEmpty(roomName))
            {
                _status = "Chưa chọn phòng. Hãy quay về Home.";
                return;
            }

            if (runner == null)
            {
                _status = "Thiếu NetworkRunner trong scene.";
                Debug.LogError("[Launcher] NetworkRunner chưa được gán.");
                return;
            }

            _status = $"Đang vào phòng {roomName}...";
            var result = await runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Shared,
                SessionName = roomName
            });
            if (!result.Ok)
            {
                _status = $"Không thể vào phòng: {result.ShutdownReason}";
                Debug.LogError($"[Launcher] Kết nối thất bại: {result.ShutdownReason}");
                return;
            }
            _status = "Đã kết nối.";
            Debug.Log($"[Launcher] Đã vào phòng '{roomName}' - Player {runner.LocalPlayer}");
            Vector3 spawnPos = Random.insideUnitCircle * spawnRadius;
            runner.Spawn(playerPrefab, spawnPos, Quaternion.identity, runner.LocalPlayer);
        }

        // Fusion tự gọi khi có người vào phòng (kể cả chính mình)
        public void PlayerJoined(PlayerRef player)
        {
            if (player == Runner.LocalPlayer) return;
            Debug.Log($"[Launcher] Player {player} đã vào phòng");
        }

        // Fusion tự gọi khi có người rời phòng
        public void PlayerLeft(PlayerRef player)
        {
            Debug.Log($"[Launcher] Player {player} đã rời phòng");
        }

        private void OnGUI()
        {
            if (string.IsNullOrEmpty(roomName) && string.IsNullOrEmpty(_status))
                return;

            if (_overlayStyle == null)
            {
                _overlayStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.UpperLeft,
                    fontSize = 16,
                    padding = new RectOffset(16, 16, 12, 12)
                };
            }

            GUILayout.BeginArea(new Rect(20f, 20f, 330f, 150f), _overlayStyle);
            GUILayout.Label($"PHÒNG: {(string.IsNullOrEmpty(roomName) ? "-" : roomName)}");
            GUILayout.Label(_status);

            if (GUILayout.Button("Về Home"))
                ReturnToHome();

            GUILayout.EndArea();
        }

        private void ReturnToHome()
        {
            if (runner != null && runner.IsRunning)
                runner.Shutdown();

            SceneManager.LoadScene("Home");
        }
    }
}
