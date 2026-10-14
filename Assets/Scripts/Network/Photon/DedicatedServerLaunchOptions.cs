using System;
using System.Collections.Generic;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Reads dedicated-server launch configuration once. Non-secret values come from the command line;
    /// room-scoped secrets come from the process environment (set by the backend's local allocator) and
    /// are removed from the environment after they are read.
    /// </summary>
    public readonly struct DedicatedServerLaunchOptions
    {
        public const string CallbackCredentialEnvironmentVariable = "SJ_SERVER_CALLBACK_CREDENTIAL";
        public const string JoinTicketKeysEnvironmentVariable = "SJ_JOIN_TICKET_KEYS";

        private static readonly Lazy<bool> IsDedicatedServerProcessCache = new Lazy<bool>(DetectDedicatedServerProcess);

        public DedicatedServerLaunchOptions(
            string sessionName,
            ushort port,
            string photonRegion,
            string backendBaseUrl,
            string serverId,
            string serverCallbackCredential,
            DedicatedServerTicketSigningKey[] joinTicketSigningKeys,
            string serverSessionId,
            int emptyRoomTimeoutSeconds,
            int joinTicketLifetimeSeconds,
            int maxPlayers)
        {
            SessionName = sessionName;
            Port = port;
            PhotonRegion = photonRegion;
            BackendBaseUrl = backendBaseUrl;
            ServerId = serverId;
            ServerCallbackCredential = serverCallbackCredential;
            JoinTicketSigningKeys = joinTicketSigningKeys;
            ServerSessionId = serverSessionId;
            EmptyRoomTimeoutSeconds = emptyRoomTimeoutSeconds;
            JoinTicketLifetimeSeconds = joinTicketLifetimeSeconds;
            MaxPlayers = maxPlayers;
        }

        public string SessionName { get; }
        public ushort Port { get; }
        public string PhotonRegion { get; }
        public string BackendBaseUrl { get; }
        public string ServerId { get; }
        public string ServerCallbackCredential { get; }
        public DedicatedServerTicketSigningKey[] JoinTicketSigningKeys { get; }
        public string ServerSessionId { get; }
        public int EmptyRoomTimeoutSeconds { get; }
        public int JoinTicketLifetimeSeconds { get; }
        public int MaxPlayers { get; }

        public bool HasBackendMetadata => !string.IsNullOrWhiteSpace(SessionName)
            && !string.IsNullOrWhiteSpace(BackendBaseUrl)
            && !string.IsNullOrWhiteSpace(ServerId)
            && !string.IsNullOrWhiteSpace(ServerCallbackCredential)
            && JoinTicketSigningKeys != null
            && JoinTicketSigningKeys.Length > 0
            && !string.IsNullOrWhiteSpace(ServerSessionId);

        /// <summary>
        /// Cached for the lifetime of the process: command-line arguments never change, and this is
        /// read from per-frame code (Render) on every peer.
        /// </summary>
        public static bool IsDedicatedServerProcess => IsDedicatedServerProcessCache.Value;

        public static DedicatedServerLaunchOptions Resolve(ushort defaultPort, int defaultMaxPlayers)
        {
            string sessionName = string.Empty;
            ushort port = defaultPort;
            string photonRegion = string.Empty;
            string backendBaseUrl = string.Empty;
            string serverId = string.Empty;
            string serverSessionId = string.Empty;
            int emptyRoomTimeoutSeconds = 300;
            int joinTicketLifetimeSeconds = 120;
            int maxPlayers = defaultMaxPlayers;
            string[] arguments = Environment.GetCommandLineArgs();

            for (int index = 0; index + 1 < arguments.Length; index++)
            {
                string name = arguments[index];
                string value = arguments[index + 1];
                if (Is(name, "-session"))
                {
                    sessionName = value;
                    index++;
                }
                else if (Is(name, "-port"))
                {
                    if (ushort.TryParse(value, out ushort parsedPort) && parsedPort > 0)
                        port = parsedPort;
                    index++;
                }
                else if (Is(name, "-photonRegion"))
                {
                    photonRegion = value;
                    index++;
                }
                else if (Is(name, "-backend"))
                {
                    backendBaseUrl = value;
                    index++;
                }
                else if (Is(name, "-serverId"))
                {
                    serverId = value;
                    index++;
                }
                else if (Is(name, "-serverSessionId"))
                {
                    serverSessionId = value;
                    index++;
                }
                else if (Is(name, "-emptyRoomTimeoutSeconds"))
                {
                    if (int.TryParse(value, out int parsedTimeout) && parsedTimeout > 0)
                        emptyRoomTimeoutSeconds = parsedTimeout;
                    index++;
                }
                else if (Is(name, "-joinTicketLifetimeSeconds"))
                {
                    if (int.TryParse(value, out int parsedLifetime) && parsedLifetime > 0)
                        joinTicketLifetimeSeconds = parsedLifetime;
                    index++;
                }
                else if (Is(name, "-maxPlayers"))
                {
                    if (int.TryParse(value, out int parsedMaxPlayers) && parsedMaxPlayers > 0)
                        maxPlayers = Mathf.Min(parsedMaxPlayers, defaultMaxPlayers);
                    index++;
                }
            }

            string callbackCredential = TakeEnvironmentSecret(CallbackCredentialEnvironmentVariable);
            DedicatedServerTicketSigningKey[] joinKeys = ParseJoinTicketKeys(TakeEnvironmentSecret(JoinTicketKeysEnvironmentVariable));

            return new DedicatedServerLaunchOptions(
                sessionName,
                port,
                photonRegion,
                backendBaseUrl,
                serverId,
                callbackCredential,
                joinKeys,
                serverSessionId,
                emptyRoomTimeoutSeconds,
                joinTicketLifetimeSeconds,
                maxPlayers);
        }

        public DedicatedServerSessionMetadata ToLocalSessionMetadata()
        {
            return new DedicatedServerSessionMetadata
            {
                roomCode = SessionName,
                photonRegion = PhotonRegion,
                serverId = ServerId,
                serverSessionId = ServerSessionId,
                backendBaseUrl = BackendBaseUrl,
                serverCallbackCredential = ServerCallbackCredential,
                joinTicketSigningKeys = JoinTicketSigningKeys,
                maxPlayers = MaxPlayers,
                emptyRoomTimeoutSeconds = EmptyRoomTimeoutSeconds,
                joinTicketLifetimeSeconds = JoinTicketLifetimeSeconds
            };
        }

        /// <summary>Format: "keyId:secret;keyId:secret" in ticket key-index order.</summary>
        internal static DedicatedServerTicketSigningKey[] ParseJoinTicketKeys(string value)
        {
            List<DedicatedServerTicketSigningKey> keys = new List<DedicatedServerTicketSigningKey>();
            if (string.IsNullOrWhiteSpace(value))
                return keys.ToArray();

            foreach (string pair in value.Split(';'))
            {
                int separator = pair.IndexOf(':');
                if (separator <= 0 || separator == pair.Length - 1)
                    continue;

                keys.Add(new DedicatedServerTicketSigningKey
                {
                    keyId = pair.Substring(0, separator),
                    secret = pair.Substring(separator + 1)
                });
            }

            return keys.ToArray();
        }

        private static string TakeEnvironmentSecret(string name)
        {
            string value = Environment.GetEnvironmentVariable(name) ?? string.Empty;
            // Child processes spawned later (crash handler, etc.) must not inherit room secrets.
            Environment.SetEnvironmentVariable(name, null);
            return value;
        }

        private static bool DetectDedicatedServerProcess()
        {
#if UNITY_SERVER
            return true;
#else
            foreach (string argument in Environment.GetCommandLineArgs())
            {
                if (Is(argument, "-server"))
                    return true;
            }

            return false;
#endif
        }

        private static bool Is(string argument, string expected)
        {
            return string.Equals(argument, expected, StringComparison.OrdinalIgnoreCase);
        }
    }
}
