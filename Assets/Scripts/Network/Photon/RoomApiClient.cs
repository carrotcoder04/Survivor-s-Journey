using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Network.Photon
{
    /// <summary>
    /// Calls the room backend API without embedding a third-party credential in Unity.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomApiClient : MonoBehaviour
    {
        [SerializeField] private string backendBaseUrl = "http://localhost:5080";
        [SerializeField] private LocalPlayerIdentityProvider playerIdentity;

        private void Awake()
        {
            if (playerIdentity == null)
                playerIdentity = GetComponent<LocalPlayerIdentityProvider>();
        }

        public Task<PlayerSessionTicketResult> EnsurePlayerAuthenticationAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (playerIdentity == null)
                playerIdentity = GetComponent<LocalPlayerIdentityProvider>();

            if (playerIdentity == null || string.IsNullOrWhiteSpace(playerIdentity.PlayerId))
            {
                return Task.FromResult(PlayerSessionTicketResult.Failure(
                    "LocalPlayerIdentityProvider is missing from the Network Root."));
            }

            return Task.FromResult(PlayerSessionTicketResult.Success(playerIdentity.PlayerId));
        }

        public async Task<RoomApiResult> CreateRoomAsync(
            string preferredRegion,
            string playerId,
            CancellationToken cancellationToken)
        {
            CreateRoomPayload payload = new CreateRoomPayload
            {
                preferredRegion = preferredRegion
            };
            return await SendAsync(
                UnityWebRequest.kHttpVerbPOST,
                "/api/rooms",
                JsonUtility.ToJson(payload),
                playerId,
                cancellationToken);
        }

        public Task<RoomApiResult> GetRoomAsync(
            string roomCode,
            string playerId,
            CancellationToken cancellationToken)
        {
            string path = "/api/rooms/" + Uri.EscapeDataString(roomCode);
            return SendAsync(UnityWebRequest.kHttpVerbGET, path, null, playerId, cancellationToken);
        }

        public Task<RoomApiResult> JoinRoomAsync(
            string roomCode,
            string displayName,
            string playerId,
            CancellationToken cancellationToken)
        {
            JoinRoomPayload payload = new JoinRoomPayload { displayName = displayName };
            return SendAsync(
                UnityWebRequest.kHttpVerbPOST,
                "/api/rooms/" + Uri.EscapeDataString(roomCode) + "/join",
                JsonUtility.ToJson(payload),
                playerId,
                cancellationToken);
        }

        private async Task<RoomApiResult> SendAsync(
            string method,
            string path,
            string jsonBody,
            string playerId,
            CancellationToken cancellationToken)
        {
            if (!TryGetRequestUrl(path, out string url))
                return RoomApiResult.Failure(0, "Backend URL is not configured.");
            if (string.IsNullOrWhiteSpace(playerId))
                return RoomApiResult.Failure(401, "Player authentication is required.");

            using (UnityWebRequest request = new UnityWebRequest(url, method))
            {
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Accept", "application/json");
                request.SetRequestHeader("X-Player-Id", playerId);
                if (!string.IsNullOrEmpty(jsonBody))
                {
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody))
                    {
                        contentType = "application/json"
                    };
                }

                UnityWebRequestAsyncOperation operation = request.SendWebRequest();
                while (!operation.isDone)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        request.Abort();
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    await Task.Yield();
                }

                if (cancellationToken.IsCancellationRequested)
                    cancellationToken.ThrowIfCancellationRequested();

                if (request.result != UnityWebRequest.Result.Success)
                    return RoomApiResult.Failure(request.responseCode, GetFailureMessage(request));

                try
                {
                    RoomApiRoom room = JsonUtility.FromJson<RoomApiRoom>(request.downloadHandler.text);
                    return room == null
                        ? RoomApiResult.Failure(request.responseCode, "Backend returned an invalid room response.")
                        : RoomApiResult.Success(request.responseCode, room);
                }
                catch (ArgumentException)
                {
                    return RoomApiResult.Failure(request.responseCode, "Backend returned invalid JSON.");
                }
            }
        }

        private bool TryGetRequestUrl(string path, out string url)
        {
            url = string.Empty;
            if (string.IsNullOrWhiteSpace(backendBaseUrl))
                return false;

            string baseUrl = backendBaseUrl.Trim().TrimEnd('/');
            if (!Uri.TryCreate(baseUrl + path, UriKind.Absolute, out Uri requestUri))
                return false;

            url = requestUri.AbsoluteUri;
            return true;
        }

        private static string GetFailureMessage(UnityWebRequest request)
        {
            switch (request.responseCode)
            {
                case 0:
                    return "Không thể kết nối máy chủ.";
                case 404:
                    return "Không tìm thấy phòng.";
                case 409:
                    return GetConflictMessage(request.downloadHandler?.text);
                case 429:
                    return "Bạn thao tác quá nhanh. Vui lòng thử lại sau ít phút.";
                case 502:
                case 503:
                    return "Dedicated Server không thể được cấp. Vui lòng thử lại.";
                default:
                    return "Không thể liên lạc backend phòng.";
            }
        }

        /// <summary>
        /// The backend returns a ProblemDetails body with a stable "code" for every 409 join refusal.
        /// </summary>
        private static string GetConflictMessage(string responseBody)
        {
            string code = string.Empty;
            if (!string.IsNullOrWhiteSpace(responseBody))
            {
                try
                {
                    code = JsonUtility.FromJson<ConflictPayload>(responseBody)?.code ?? string.Empty;
                }
                catch (ArgumentException)
                {
                    code = string.Empty;
                }
            }

            switch (code)
            {
                case "RoomFull":
                    return "Phòng đã đủ người.";
                case "MatchStarted":
                    return "Trận đấu đã bắt đầu, không thể tham gia.";
                case "RoomClosed":
                    return "Phòng đã kết thúc.";
                default:
                    return "Phòng chưa sẵn sàng để tham gia.";
            }
        }

        [Serializable]
        private sealed class ConflictPayload
        {
            public string code;
        }

        [Serializable]
        private sealed class CreateRoomPayload
        {
            public string preferredRegion;
        }

        [Serializable]
        private sealed class JoinRoomPayload
        {
            public string displayName;
        }
    }
}
