using System;
using System.IO;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Decides whether this process runs as a Dedicated Server and reads its settings.
    /// A dedicated server logs in to SurvivalsJourneyServer with a shared secret, waits idle, and runs
    /// the rooms the backend assigns to it (one at a time).
    /// <list type="bullet">
    /// <item>Build: UNITY_SERVER or the "-server" argument. Secret from "-serverSecret" or SJ_GAME_SERVER_SECRET.</item>
    /// <item>Editor: menu Tools/Network/Run As Dedicated Server, or a ParrelSync clone whose argument contains "server".
    /// Secret from Tools/Network/Dedicated Server Secret (defaults to the backend's development secret).</item>
    /// </list>
    /// </summary>
    public static class DedicatedServerLaunchOptions
    {
        public const string SecretEnvironmentVariable = "SJ_GAME_SERVER_SECRET";
        public const string DevelopmentSecret = "dev-server-secret";
        public const ushort DefaultPort = 27015;

        private static bool? _isDedicatedServerProcess;

        /// <summary>
        /// Cached for the play session: it is read from per-frame code (Render) on every peer.
        /// </summary>
        public static bool IsDedicatedServerProcess
        {
            get
            {
                if (!_isDedicatedServerProcess.HasValue)
                    _isDedicatedServerProcess = Detect();

                return _isDedicatedServerProcess.Value;
            }
        }

        public static ushort Port
        {
            get
            {
                string value = GetArgument("-port");
                return ushort.TryParse(value, out ushort port) && port > 0 ? port : DefaultPort;
            }
        }

        public static string ServerName
        {
            get
            {
                string value = GetArgument("-serverName");
                return string.IsNullOrWhiteSpace(value) ? $"{Environment.MachineName}-{Application.productName}" : value;
            }
        }

        public static string Secret
        {
            get
            {
#if UNITY_EDITOR
                string editorSecret = UnityEditor.EditorPrefs.GetString(EditorSecretKey, string.Empty);
                if (!string.IsNullOrEmpty(editorSecret))
                    return editorSecret;
#endif
                string value = GetArgument("-serverSecret");
                if (string.IsNullOrEmpty(value))
                    value = Environment.GetEnvironmentVariable(SecretEnvironmentVariable);

#if UNITY_EDITOR
                if (string.IsNullOrEmpty(value))
                    value = DevelopmentSecret;
#endif
                return value ?? string.Empty;
            }
        }

#if UNITY_EDITOR
        /// <summary>EditorPrefs are shared by every project on the machine, so keys include the project path.</summary>
        public static string EditorModeKey => "Survivor.DedicatedServer.Enabled." + Application.dataPath;
        public static string EditorSecretKey => "Survivor.DedicatedServer.Secret." + Application.dataPath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode()
        {
            // Without domain reload the cached value would survive a toggle between two Play sessions.
            _isDedicatedServerProcess = null;
        }
#endif

        private static bool Detect()
        {
#if UNITY_SERVER
            return true;
#else
#if UNITY_EDITOR
            if (UnityEditor.EditorPrefs.GetBool(EditorModeKey, false) || IsParrelSyncServerClone())
                return true;
#endif
            foreach (string argument in Environment.GetCommandLineArgs())
            {
                if (string.Equals(argument, "-server", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
#endif
        }

#if UNITY_EDITOR
        /// <summary>ParrelSync marks clones with ".clone" and stores the clone argument in ".parrelsyncarg".</summary>
        private static bool IsParrelSyncServerClone()
        {
            string projectPath = Directory.GetParent(Application.dataPath)?.FullName;
            if (string.IsNullOrEmpty(projectPath) || !File.Exists(Path.Combine(projectPath, ".clone")))
                return false;

            string argumentPath = Path.Combine(projectPath, ".parrelsyncarg");
            return File.Exists(argumentPath)
                && File.ReadAllText(argumentPath).IndexOf("server", StringComparison.OrdinalIgnoreCase) >= 0;
        }
#endif

        private static string GetArgument(string name)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int index = 0; index + 1 < arguments.Length; index++)
            {
                if (string.Equals(arguments[index], name, StringComparison.OrdinalIgnoreCase))
                    return arguments[index + 1];
            }

            return string.Empty;
        }
    }
}
