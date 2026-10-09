using UnityEngine;

namespace Services
{
    [AddComponentMenu("")]
    [DefaultExecutionOrder(-1000)]
    public class GameServicesRunner : MonoBehaviour
    {
        private GameServices services;

        internal void Bind(GameServices target)
        {
            services = target;
        }

        private void Start()
        {
            services?.Initialize();
        }

        private void Update()
        {
            services?.Tick();
        }

        private void OnApplicationPause(bool paused)
        {
            services?.ApplicationPause(paused);
        }

        private void OnDestroy()
        {
            services?.Shutdown();
        }
    }
}
