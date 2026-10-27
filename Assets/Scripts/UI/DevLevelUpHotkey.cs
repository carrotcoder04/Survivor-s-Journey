using Network.Photon;
using UnityEngine;

namespace Gameplay.UI
{
    /// <summary>
    /// Testing only (editor / development builds): Space asks the server for one team level,
    /// which grants every player one skill point. The class stays in release builds (no missing
    /// script on the HUD) but does nothing there.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DevLevelUpHotkey : MonoBehaviour
    {
        [SerializeField] private KeyCode key = KeyCode.Space;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void Update()
        {
            if (Input.GetKeyDown(key))
                PlayerProgression.FindLocal()?.RequestDebugLevelUp();
        }
#endif
    }
}
