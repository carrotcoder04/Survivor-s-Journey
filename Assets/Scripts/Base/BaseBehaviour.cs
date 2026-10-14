using Localizations;
using Network;
using Network.Session;
using Services;
using UnityEngine;

namespace Base
{
    public class BaseBehaviour : MonoBehaviour
    {
        public static GameServices GameServices => GameServices.Instance;
        public static LanguageManager LanguageManager => GameServices.LanguageManager;
        public static Language CurrentLanguage => LanguageManager.Current;
        public static NetworkManager NetworkManager => GameServices.NetworkManager;
        public static Client Client => NetworkManager.Client;
    }
}
