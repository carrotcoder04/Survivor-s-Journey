using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Combat buttons carried in Fusion input. Slot numbers match PlayerCombat combat slots.
    /// </summary>
    public enum PlayerInputButton
    {
        BasicAttack = 0,
        Skill1 = 1,
        Skill2 = 2,
        Skill3 = 3,
        Skill4 = 4,
        /// <summary>Drops the skill being aimed without casting it (HUD cancel zone / right mouse).</summary>
        CancelAim = 5,
        /// <summary>Drinks a health potion (PlayerPotions).</summary>
        UseHealthPotion = 6,
        /// <summary>Drinks a mana potion (PlayerPotions).</summary>
        UseManaPotion = 7
    }

    /// <summary>
    /// Shared Fusion input contract for every player character. Buttons are level signals (held),
    /// so a press that lands in a dropped input tick is not lost.
    /// </summary>
    public struct NetworkPlayerInput : INetworkInput
    {
        public Vector2 Move;
        /// <summary>Normalized skill aim direction, or zero when the player is not aiming.</summary>
        public Vector2 Aim;
        public NetworkButtons Buttons;
        /// <summary>Enemy the player selected (TargetSelection); default when nothing is selected.</summary>
        public NetworkId Target;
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
