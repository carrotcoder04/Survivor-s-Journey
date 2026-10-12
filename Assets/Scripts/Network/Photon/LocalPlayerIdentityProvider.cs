using System;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Provides a stable, non-secret identity for a local game installation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalPlayerIdentityProvider : MonoBehaviour
    {
        private const string PlayerIdKey = "Survivor.LocalPlayerId";

        public string PlayerId { get; private set; }

        private void Awake()
        {
            PlayerId = GetOrCreatePlayerId();
        }

        private static string GetOrCreatePlayerId()
        {
            string key = GetPlayerIdKey();
            string existing = PlayerPrefs.GetString(key, string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(existing))
                return existing;

            string generated = Guid.NewGuid().ToString("N");
            PlayerPrefs.SetString(key, generated);
            PlayerPrefs.Save();
            return generated;
        }

        /// <summary>
        /// Editor and development builds on one machine share PlayerPrefs, which would give two test
        /// clients the same identity (the server rejects duplicates). Scope the key per install path,
        /// and optionally per "-playerSlot N" argument when two builds run from the same folder.
        /// </summary>
        private static string GetPlayerIdKey()
        {
            if (!Application.isEditor && !Debug.isDebugBuild)
                return PlayerIdKey;

            string key = $"{PlayerIdKey}.{Application.dataPath.GetHashCode():X8}";
            string[] arguments = Environment.GetCommandLineArgs();
            for (int index = 0; index < arguments.Length - 1; index++)
            {
                if (string.Equals(arguments[index], "-playerSlot", StringComparison.OrdinalIgnoreCase))
                    return $"{key}.{arguments[index + 1]}";
            }

            return key;
        }
    }
}
