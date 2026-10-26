using Network.Photon;
using UnityEditor;
using UnityEngine;

namespace Network.Editor
{
    /// <summary>
    /// Menu: Tools > Network > Run As Dedicated Server (bật/tắt) và Dedicated Server Secret...
    /// Bật thì lần Play sau Editor này là Dedicated Server: Boot kết nối SurvivalsJourneyServer, đăng nhập bằng
    /// secret chung, vào Home chờ backend giao phòng. Lưu theo từng project (bản clone ParrelSync có cài đặt riêng;
    /// clone có argument chứa "server" luôn chạy ở chế độ server).
    /// </summary>
    public static class DedicatedServerMenu
    {
        private const string ToggleMenu = "Tools/Network/Run As Dedicated Server";

        [MenuItem(ToggleMenu, priority = 100)]
        private static void Toggle()
        {
            bool enabled = !EditorPrefs.GetBool(DedicatedServerLaunchOptions.EditorModeKey, false);
            EditorPrefs.SetBool(DedicatedServerLaunchOptions.EditorModeKey, enabled);
            Debug.Log(enabled
                ? "[SERVER] Lần Play tới Editor này chạy như Dedicated Server (bắt đầu từ scene Boot)."
                : "[SERVER] Đã tắt chế độ Dedicated Server cho Editor này.");
        }

        [MenuItem(ToggleMenu, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(ToggleMenu, EditorPrefs.GetBool(DedicatedServerLaunchOptions.EditorModeKey, false));
            return !EditorApplication.isPlaying;
        }

        [MenuItem("Tools/Network/Dedicated Server Secret...", priority = 101)]
        private static void OpenSecretWindow()
        {
            EditorWindow.GetWindow<DedicatedServerSecretWindow>(true, "Dedicated Server Secret").Show();
        }
    }

    /// <summary>Secret phải khớp Match:ServerSecret của backend. Để trống thì dùng secret development mặc định.</summary>
    public sealed class DedicatedServerSecretWindow : EditorWindow
    {
        private string secret;

        private void OnEnable()
        {
            secret = EditorPrefs.GetString(DedicatedServerLaunchOptions.EditorSecretKey, string.Empty);
            minSize = new Vector2(420, 110);
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                $"Phải khớp Match:ServerSecret của SurvivalsJourneyServer. Để trống: \"{DedicatedServerLaunchOptions.DevelopmentSecret}\".",
                MessageType.Info);
            secret = EditorGUILayout.PasswordField("Secret", secret);
            if (GUILayout.Button("Lưu"))
            {
                EditorPrefs.SetString(DedicatedServerLaunchOptions.EditorSecretKey, secret ?? string.Empty);
                Close();
            }
        }
    }
}
