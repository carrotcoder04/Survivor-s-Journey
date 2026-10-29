using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>Pure rules for the in-match health / mana potions (PlayerPotions applies them on the server).</summary>
    public static class PotionRules
    {
        public static bool CanUse(int count, bool cooldownReady, bool isDead, bool gameplayAllowed)
        {
            return count > 0 && cooldownReady && !isDead && gameplayAllowed;
        }

        /// <summary>Cooldown overlay fill: remaining / duration in 0..1 (0 without a duration).</summary>
        public static float CooldownFill(float remaining, float duration)
        {
            return duration > 0f ? Mathf.Clamp01(remaining / duration) : 0f;
        }
    }
}
