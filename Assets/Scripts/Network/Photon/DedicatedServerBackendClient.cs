using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Network.Photon
{
    /// <summary>
    /// Sends authenticated lifecycle callbacks from a dedicated server to the room backend.
    /// Every callback is idempotent on the backend, so retrying after a timeout is safe.
    /// The credential is sent only in the X-Server-Ticket header and is never logged.
    /// </summary>
    public sealed class DedicatedServerBackendClient
    {
        private const int CallbackTimeoutSeconds = 10;

        public IEnumerator ReportFusionStarting(DedicatedServerSessionMetadata metadata)
        {
            return PostWithRetry(metadata, "fusion-starting", JsonUtility.ToJson(new SessionRequest(metadata)), 2, null);
        }

        public IEnumerator ReportFusionReadyWithRetry(
            DedicatedServerSessionMetadata metadata,
            int maximumAttempts,
            Action<bool> completed)
        {
            return PostWithRetry(
                metadata,
                "fusion-ready",
                JsonUtility.ToJson(new FusionReadyRequest(metadata)),
                maximumAttempts,
                completed);
        }

        public IEnumerator ReportPlayers(DedicatedServerSessionMetadata metadata, IReadOnlyList<string> userIds, Action<bool> completed)
        {
            return PostWithRetry(
                metadata,
                "players",
                JsonUtility.ToJson(new PlayersRequest(metadata, userIds)),
                2,
                completed);
        }

        public IEnumerator ReportMatchStarted(DedicatedServerSessionMetadata metadata)
        {
            return PostWithRetry(metadata, "match-started", JsonUtility.ToJson(new SessionRequest(metadata)), 3, null);
        }

        public IEnumerator ReportEnded(DedicatedServerSessionMetadata metadata, string reason, MatchEndReport result)
        {
            return PostWithRetry(
                metadata,
                "ended",
                JsonUtility.ToJson(new EndedRequest(metadata, reason, result)),
                3,
                null);
        }

        public IEnumerator ReportFailed(DedicatedServerSessionMetadata metadata, string reason, string message)
        {
            return PostWithRetry(
                metadata,
                "failed",
                JsonUtility.ToJson(new FailedRequest(metadata, reason, message)),
                2,
                null);
        }

        private static IEnumerator PostWithRetry(
            DedicatedServerSessionMetadata metadata,
            string callbackName,
            string json,
            int maximumAttempts,
            Action<bool> completed)
        {
            int attempts = Math.Max(1, maximumAttempts);
            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                bool acknowledged = false;
                bool retryable = true;
                yield return Post(metadata, callbackName, json, (success, canRetry) =>
                {
                    acknowledged = success;
                    retryable = canRetry;
                });

                if (acknowledged)
                {
                    completed?.Invoke(true);
                    yield break;
                }

                if (!retryable)
                    break;

                if (attempt < attempts)
                    yield return new WaitForSecondsRealtime(attempt);
            }

            completed?.Invoke(false);
        }

        private static IEnumerator Post(
            DedicatedServerSessionMetadata metadata,
            string callbackName,
            string json,
            Action<bool, bool> completed)
        {
            string validationError = "Session metadata is missing.";
            if (metadata == null || !metadata.IsValid(out validationError))
            {
                Debug.LogError($"[BACKEND] Cannot report {callbackName}: {validationError}");
                completed?.Invoke(false, false);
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
                request.SetRequestHeader("X-Server-Ticket", metadata.serverCallbackCredential);

                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    // 4xx (except 408/429) will not succeed on retry; network errors and 5xx may.
                    long code = request.responseCode;
                    bool retryable = code == 0 || code == 408 || code == 429 || code >= 500;
                    Debug.LogError($"[BACKEND] {callbackName} callback failed: {code} {request.error}");
                    completed?.Invoke(false, retryable);
                    yield break;
                }

                Debug.Log($"[BACKEND] {callbackName} callback confirmed.");
                completed?.Invoke(true, false);
            }
        }

        [Serializable]
        private class SessionRequest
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
        private sealed class FusionReadyRequest : SessionRequest
        {
            public string photonRegion;

            public FusionReadyRequest(DedicatedServerSessionMetadata metadata)
                : base(metadata)
            {
                photonRegion = metadata.photonRegion;
            }
        }

        [Serializable]
        private sealed class PlayersRequest : SessionRequest
        {
            public string[] userIds;

            public PlayersRequest(DedicatedServerSessionMetadata metadata, IReadOnlyList<string> users)
                : base(metadata)
            {
                userIds = new string[users?.Count ?? 0];
                for (int index = 0; index < userIds.Length; index++)
                    userIds[index] = users[index];
            }
        }

        [Serializable]
        private sealed class EndedRequest : SessionRequest
        {
            public string reason;
            public MatchEndReport result;

            public EndedRequest(DedicatedServerSessionMetadata metadata, string reason, MatchEndReport result)
                : base(metadata)
            {
                this.reason = reason;
                this.result = result;
            }
        }

        [Serializable]
        private sealed class FailedRequest : SessionRequest
        {
            public string reason;
            public string message;

            public FailedRequest(DedicatedServerSessionMetadata metadata, string reason, string message)
                : base(metadata)
            {
                this.reason = reason;
                this.message = message;
            }
        }
    }

    /// <summary>
    /// Authoritative match outcome sent with the "ended" callback (JsonUtility-serializable).
    /// Mirrors the backend's ServerMatchResultDto.
    /// </summary>
    [Serializable]
    public sealed class MatchEndReport
    {
        public string outcome;
        public int wavesCleared;
        public int teamLevel;
        public MatchEndPlayerReward[] rewards = Array.Empty<MatchEndPlayerReward>();
    }

    [Serializable]
    public sealed class MatchEndPlayerReward
    {
        public string userId;
        public int gold;
        public MatchEndRewardItem[] items = Array.Empty<MatchEndRewardItem>();
    }

    [Serializable]
    public sealed class MatchEndRewardItem
    {
        public string kind;
        public string tier;
        public int amount;
    }
}
