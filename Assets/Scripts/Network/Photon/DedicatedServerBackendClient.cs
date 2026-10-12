using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Network.Photon
{
    /// <summary>
    /// Sends authenticated lifecycle callbacks from a dedicated server to the room backend.
    /// </summary>
    public sealed class DedicatedServerBackendClient
    {
        private const int CallbackTimeoutSeconds = 10;

        public IEnumerator ReportFusionStarting(DedicatedServerSessionMetadata metadata)
        {
            return Post(
                metadata,
                "fusion-starting",
                JsonUtility.ToJson(new SessionRequest(metadata)));
        }

        public IEnumerator ReportFusionReady(DedicatedServerSessionMetadata metadata)
        {
            return Post(
                metadata,
                "fusion-ready",
                JsonUtility.ToJson(new FusionReadyRequest(metadata)));
        }

        public IEnumerator ReportFusionReadyWithRetry(
            DedicatedServerSessionMetadata metadata,
            int maximumAttempts,
            Action<bool> completed)
        {
            int attempts = Math.Max(1, maximumAttempts);
            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                bool acknowledged = false;
                yield return Post(
                    metadata,
                    "fusion-ready",
                    JsonUtility.ToJson(new FusionReadyRequest(metadata)),
                    success => acknowledged = success);

                if (acknowledged)
                {
                    completed?.Invoke(true);
                    yield break;
                }

                if (attempt < attempts)
                    yield return new WaitForSeconds(attempt);
            }

            completed?.Invoke(false);
        }

        public IEnumerator ReportMatchStarted(DedicatedServerSessionMetadata metadata)
        {
            return Post(
                metadata,
                "match-started",
                JsonUtility.ToJson(new SessionRequest(metadata)));
        }

        public IEnumerator ReportEnded(DedicatedServerSessionMetadata metadata, string reason)
        {
            return Post(
                metadata,
                "ended",
                JsonUtility.ToJson(new EndedRequest(metadata, reason)));
        }

        public IEnumerator ReportFailed(DedicatedServerSessionMetadata metadata, string reason, string message)
        {
            return Post(
                metadata,
                "failed",
                JsonUtility.ToJson(new FailedRequest(metadata, reason, message)));
        }

        private static IEnumerator Post(
            DedicatedServerSessionMetadata metadata,
            string callbackName,
            string json,
            Action<bool> completed = null)
        {
            string validationError = "Session metadata is missing.";
            if (metadata == null || !metadata.IsValid(out validationError))
            {
                Debug.LogError($"[BACKEND] Cannot report {callbackName}: {validationError}");
                completed?.Invoke(false);
                yield break;
            }

            string url = metadata.backendBaseUrl.TrimEnd('/') + "/api/server-callbacks/" + callbackName;
            byte[] body = Encoding.UTF8.GetBytes(json);
            using (UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(body)
                {
                    contentType = "application/json"
                };
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = CallbackTimeoutSeconds;
                request.SetRequestHeader("Accept", "application/json");
                request.SetRequestHeader("X-Server-Ticket", metadata.serverTicket);

                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogError(
                        $"[BACKEND] {callbackName} callback failed: {request.responseCode} {request.error}");
                    completed?.Invoke(false);
                    yield break;
                }

                Debug.Log($"[BACKEND] {callbackName} callback confirmed.");
                completed?.Invoke(true);
            }
        }

        [Serializable]
        private sealed class SessionRequest
        {
            public string roomCode;
            public string serverId;
            public string serverSessionId;

            public SessionRequest(DedicatedServerSessionMetadata metadata)
            {
                roomCode = metadata.roomCode;
                serverId = metadata.serverId;
                serverSessionId = metadata.serverSessionId;
            }
        }

        [Serializable]
        private sealed class FusionReadyRequest
        {
            public string roomCode;
            public string serverId;
            public string serverSessionId;
            public string photonRegion;

            public FusionReadyRequest(DedicatedServerSessionMetadata metadata)
            {
                roomCode = metadata.roomCode;
                serverId = metadata.serverId;
                serverSessionId = metadata.serverSessionId;
                photonRegion = metadata.photonRegion;
            }
        }

        [Serializable]
        private sealed class EndedRequest
        {
            public string roomCode;
            public string serverId;
            public string serverSessionId;
            public string reason;

            public EndedRequest(DedicatedServerSessionMetadata metadata, string reason)
            {
                roomCode = metadata.roomCode;
                serverId = metadata.serverId;
                serverSessionId = metadata.serverSessionId;
                this.reason = reason;
            }
        }

        [Serializable]
        private sealed class FailedRequest
        {
            public string roomCode;
            public string serverId;
            public string serverSessionId;
            public string reason;
            public string message;

            public FailedRequest(DedicatedServerSessionMetadata metadata, string reason, string message)
            {
                roomCode = metadata.roomCode;
                serverId = metadata.serverId;
                serverSessionId = metadata.serverSessionId;
                this.reason = reason;
                this.message = message;
            }
        }
    }
}
