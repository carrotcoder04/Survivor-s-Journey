using System;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Compatibility shell for scenes created before RoomPanelController became
    /// the single lobby view. It intentionally registers no listeners.
    /// </summary>
    [Obsolete("Use Gameplay.RoomPanelController for lobby UI.")]
    [DisallowMultipleComponent]
    public sealed class LobbyUI : MonoBehaviour
    {
    }
}
