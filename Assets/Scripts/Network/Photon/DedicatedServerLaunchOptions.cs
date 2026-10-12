using System;
using System.Collections.Generic;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Reads dedicated-server command-line configuration without exposing it to gameplay code.
    /// </summary>
    public readonly struct DedicatedServerLaunchOptions
    {
        public DedicatedServerLaunchOptions(
            string sessionName,
            ushort port,
            string photonRegion,
            string backendBaseUrl,
            string serverId,
            string serverTicket,
            string serverTicketSecret,
            DedicatedServerTicketSigningKey[] joinTicketSigningKeys,
            string serverSessionId,
            int emptyRoomTimeoutSeconds,
            int joinTicketLifetimeSeconds,
            string gamePortName)
        {
            SessionName = sessionName;
            Port = port;
            PhotonRegion = photonRegion;
            BackendBaseUrl = backendBaseUrl;
            ServerId = serverId;
            ServerTicket = serverTicket;
            ServerTicketSecret = serverTicketSecret;
            JoinTicketSigningKeys = joinTicketSigningKeys;
            ServerSessionId = serverSessionId;
            EmptyRoomTimeoutSeconds = emptyRoomTimeoutSeconds;
            JoinTicketLifetimeSeconds = joinTicketLifetimeSeconds;
            GamePortName = gamePortName;
        }

        public string SessionName { get; }
        public ushort Port { get; }
        public string PhotonRegion { get; }
        public string BackendBaseUrl { get; }
        public string ServerId { get; }
        public string ServerTicket { get; }
        public string ServerTicketSecret { get; }
        public DedicatedServerTicketSigningKey[] JoinTicketSigningKeys { get; }
        public string ServerSessionId { get; }
        public int EmptyRoomTimeoutSeconds { get; }
        public int JoinTicketLifetimeSeconds { get; }
        public string GamePortName { get; }

        public bool HasBackendMetadata => !string.IsNullOrWhiteSpace(BackendBaseUrl)
            && !string.IsNullOrWhiteSpace(ServerId)
            && !string.IsNullOrWhiteSpace(ServerTicket)
            && !string.IsNullOrWhiteSpace(ServerTicketSecret)
            && JoinTicketSigningKeys != null
            && JoinTicketSigningKeys.Length > 0
            && !string.IsNullOrWhiteSpace(ServerSessionId);

        public static bool IsDedicatedServerProcess
        {
            get
            {
#if UNITY_SERVER
                return true;
#else
                return HasArgument("-server");
#endif
            }
        }

        public static DedicatedServerLaunchOptions Resolve(string defaultSessionName, ushort defaultPort)
        {
            string sessionName = defaultSessionName;
            ushort port = defaultPort;
            string photonRegion = string.Empty;
            string backendBaseUrl = string.Empty;
            string serverId = string.Empty;
            string serverTicket = string.Empty;
            string serverTicketSecret = string.Empty;
            List<DedicatedServerTicketSigningKey> joinTicketSigningKeys = new List<DedicatedServerTicketSigningKey>();
            string pendingJoinTicketKeyId = "current";
            string serverSessionId = string.Empty;
            int emptyRoomTimeoutSeconds = 300;
            int joinTicketLifetimeSeconds = 300;
            string gamePortName = "gamePort";
            string[] arguments = Environment.GetCommandLineArgs();

            for (int index = 0; index < arguments.Length; index++)
            {
                if (string.Equals(arguments[index], "-session", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length)
                {
                    sessionName = arguments[++index];
                }
                else if (string.Equals(arguments[index], "-port", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length
                    && ushort.TryParse(arguments[++index], out ushort parsedPort)
                    && parsedPort > 0)
                {
                    port = parsedPort;
                }
                else if (string.Equals(arguments[index], "-photonRegion", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length)
                {
                    photonRegion = arguments[++index];
                }
                else if (string.Equals(arguments[index], "-backend", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length)
                {
                    backendBaseUrl = arguments[++index];
                }
                else if (string.Equals(arguments[index], "-serverId", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length)
                {
                    serverId = arguments[++index];
                }
                else if (string.Equals(arguments[index], "-serverTicket", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length)
                {
                    serverTicket = arguments[++index];
                }
                else if (string.Equals(arguments[index], "-serverTicketSecret", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length)
                {
                    serverTicketSecret = arguments[++index];
                }
                else if (string.Equals(arguments[index], "-joinTicketKeyId", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length)
                {
                    pendingJoinTicketKeyId = arguments[++index];
                }
                else if (string.Equals(arguments[index], "-joinTicketSecret", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length)
                {
                    joinTicketSigningKeys.Add(new DedicatedServerTicketSigningKey
                    {
                        keyId = pendingJoinTicketKeyId,
                        secret = arguments[++index]
                    });
                    pendingJoinTicketKeyId = "current";
                }
                else if (string.Equals(arguments[index], "-serverSessionId", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length)
                {
                    serverSessionId = arguments[++index];
                }
                else if (string.Equals(arguments[index], "-emptyRoomTimeoutSeconds", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length
                    && int.TryParse(arguments[++index], out int parsedTimeout)
                    && parsedTimeout > 0)
                {
                    emptyRoomTimeoutSeconds = parsedTimeout;
                }
                else if (string.Equals(arguments[index], "-joinTicketLifetimeSeconds", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length
                    && int.TryParse(arguments[++index], out int parsedLifetime)
                    && parsedLifetime > 0)
                {
                    joinTicketLifetimeSeconds = parsedLifetime;
                }
                else if (string.Equals(arguments[index], "-gamePortName", StringComparison.OrdinalIgnoreCase)
                    && index + 1 < arguments.Length)
                {
                    gamePortName = arguments[++index];
                }
            }

            return new DedicatedServerLaunchOptions(
                sessionName,
                port,
                photonRegion,
                backendBaseUrl,
                serverId,
                serverTicket,
                serverTicketSecret,
                joinTicketSigningKeys.ToArray(),
                serverSessionId,
                emptyRoomTimeoutSeconds,
                joinTicketLifetimeSeconds,
                gamePortName);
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
                serverTicket = ServerTicket,
                serverTicketSecret = ServerTicketSecret,
                joinTicketSigningKeys = JoinTicketSigningKeys,
                maxPlayers = LobbyManager.MaxPlayers,
                emptyRoomTimeoutSeconds = EmptyRoomTimeoutSeconds,
                joinTicketLifetimeSeconds = JoinTicketLifetimeSeconds
            };
        }

        private static bool HasArgument(string expectedArgument)
        {
            foreach (string argument in Environment.GetCommandLineArgs())
            {
                if (string.Equals(argument, expectedArgument, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}
