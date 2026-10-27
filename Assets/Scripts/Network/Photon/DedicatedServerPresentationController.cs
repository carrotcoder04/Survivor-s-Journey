using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Network.Photon
{
    /// <summary>
    /// Disables presentation-only scene objects while preserving network simulation.
    /// </summary>
    [DefaultExecutionOrder(-999)]
    [DisallowMultipleComponent]
    public sealed class DedicatedServerPresentationController : MonoBehaviour
    {
        public static void EnsureOn(GameObject root)
        {
            if (root.GetComponent<DedicatedServerPresentationController>() == null)
                root.AddComponent<DedicatedServerPresentationController>();
        }

        private void Awake()
        {
            if (!DedicatedServerLaunchOptions.IsDedicatedServerProcess)
            {
                enabled = false;
                return;
            }

            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += HandleSceneLoaded;
            DisablePresentation();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void HandleSceneLoaded(Scene _, LoadSceneMode __)
        {
            DisablePresentation();
        }

        private static void DisablePresentation()
        {
            foreach (Camera camera in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                camera.enabled = false;

            foreach (AudioListener listener in Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                listener.enabled = false;

            foreach (AudioSource source in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                source.enabled = false;

            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                canvas.gameObject.SetActive(false);

            foreach (EventSystem eventSystem in Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
                eventSystem.gameObject.SetActive(false);
        }
    }
}
