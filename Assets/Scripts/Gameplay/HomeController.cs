using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// Handles the serialized Home scene UI and passes the selected room to Multiplayer.
    /// The Canvas and its controls are serialized in the Home scene.
    /// </summary>
    public class HomeController : MonoBehaviour
    {
        public const string RoomPlayerPrefsKey = "Survivor.RoomName";

        [SerializeField] private InputField roomCodeInput;
        [SerializeField] private Text statusText;
        [SerializeField] private Button createButton;
        [SerializeField] private Button joinButton;
        [SerializeField] private string multiplayerSceneName = "Multiplayer";
        [SerializeField] private int roomCodeLength = 6;

        private bool _isLoading;

        private void Awake()
        {
            if (!ValidateUiReferences())
                return;

            createButton.onClick.AddListener(CreateRoom);
            joinButton.onClick.AddListener(JoinRoomFromInput);
        }

        private void OnDestroy()
        {
            if (createButton != null)
                createButton.onClick.RemoveListener(CreateRoom);
            if (joinButton != null)
                joinButton.onClick.RemoveListener(JoinRoomFromInput);
        }

        private bool ValidateUiReferences()
        {
            if (roomCodeInput != null && statusText != null && createButton != null && joinButton != null)
                return true;

            Debug.LogError("[HomeController] UI references are missing. Assign the Home scene UI references in the Inspector.");
            return false;
        }

        private void CreateRoom()
        {
            JoinRoom(GenerateRoomCode());
        }

        private void JoinRoomFromInput()
        {
            JoinRoom(roomCodeInput != null ? roomCodeInput.text : string.Empty);
        }

        private void JoinRoom(string roomCode)
        {
            if (_isLoading)
                return;

            roomCode = NormalizeRoomCode(roomCode);
            if (!IsValidRoomCode(roomCode))
            {
                SetStatus("Mã phòng cần có từ 3 đến 12 ký tự chữ hoặc số.");
                return;
            }

            PlayerPrefs.SetString(RoomPlayerPrefsKey, roomCode);
            PlayerPrefs.Save();

            _isLoading = true;
            createButton.interactable = false;
            joinButton.interactable = false;
            roomCodeInput.interactable = false;
            SetStatus($"Đang vào phòng {roomCode}...");

            SceneManager.LoadScene(multiplayerSceneName);
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message;
        }

        private string GenerateRoomCode()
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            int length = Mathf.Clamp(roomCodeLength, 3, 12);
            var code = new System.Text.StringBuilder(length);

            for (int i = 0; i < length; i++)
                code.Append(alphabet[Random.Range(0, alphabet.Length)]);

            return code.ToString();
        }

        private static string NormalizeRoomCode(string roomCode)
        {
            if (string.IsNullOrWhiteSpace(roomCode))
                return string.Empty;

            return roomCode.Trim().ToUpperInvariant();
        }

        private static bool IsValidRoomCode(string roomCode)
        {
            if (roomCode.Length < 3 || roomCode.Length > 12)
                return false;

            foreach (char character in roomCode)
            {
                if (!char.IsLetterOrDigit(character))
                    return false;
            }

            return true;
        }
    }
}
