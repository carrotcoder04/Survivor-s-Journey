using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Shared Fusion input contract for every player character.
    /// </summary>
    public struct NetworkPlayerInput : INetworkInput
    {
        public Vector2 Move;
        public NetworkBool SkillHeld;
        public NetworkBool SkillPressed;
    }

    /// <summary>
    /// Base class that keeps player behaviours on the Fusion input path.
    /// </summary>
    public abstract class NetworkPlayerController : NetworkBehaviour
    {
        protected bool TryGetPlayerInput(out NetworkPlayerInput input)
        {
            return GetInput(out input);
        }
    }
}
