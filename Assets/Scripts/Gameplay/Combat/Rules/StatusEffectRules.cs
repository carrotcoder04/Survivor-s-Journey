using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>
    /// Pure status-effect rules: stacking, boss immunity, shield absorption and damage reduction.
    /// CharacterStatus applies them on the server; they are unit tested here.
    /// </summary>
    public static class StatusEffectRules
    {
        public const float MaxSlow = 0.9f;
        public const float BossSlowFactor = 0.5f;

        /// <summary>Instant effects act once on apply and are never stored.</summary>
        public static bool IsInstant(StatusEffectType type)
        {
            return type == StatusEffectType.Knockback || type == StatusEffectType.Pull || type == StatusEffectType.Heal;
        }

        /// <summary>Boss / mini boss: immune to Stun, Knockback and Pull; Slow is halved; everything else as is.</summary>
        /// <returns>False when the receiver is immune.</returns>
        public static bool AdjustForTier(StatusEffectType type, float magnitude, bool bossTier, out float adjusted)
        {
            adjusted = magnitude;
            if (!bossTier)
                return true;

            switch (type)
            {
                case StatusEffectType.Stun:
                case StatusEffectType.Knockback:
                case StatusEffectType.Pull:
                    return false;
                case StatusEffectType.Slow:
                    adjusted = magnitude * BossSlowFactor;
                    return true;
                default:
                    return true;
            }
        }

        /// <summary>Re-applying the same effect refreshes it: the stronger magnitude and the longer time win.</summary>
        public static void Merge(
            float currentMagnitude,
            float currentRemaining,
            float newMagnitude,
            float newDuration,
            out float magnitude,
            out float remaining)
        {
            magnitude = Mathf.Max(currentMagnitude, newMagnitude);
            remaining = Mathf.Max(currentRemaining, newDuration);
        }

        /// <returns>Damage left for health after the shield absorbs what it can.</returns>
        public static float AbsorbWithShield(float damage, float shield, out float shieldLeft)
        {
            float absorbed = Mathf.Min(Mathf.Max(0f, damage), Mathf.Max(0f, shield));
            shieldLeft = Mathf.Max(0f, shield) - absorbed;
            return Mathf.Max(0f, damage) - absorbed;
        }

        /// <summary>Damage reduction first, then the shield.</summary>
        public static float ApplyIncomingDamage(float damage, float reduction, float shield, out float shieldLeft)
        {
            float reduced = Mathf.Max(0f, damage) * (1f - Mathf.Clamp01(reduction));
            return AbsorbWithShield(reduced, shield, out shieldLeft);
        }

        public static float SlowMultiplier(float magnitude)
        {
            return 1f - Mathf.Clamp(magnitude, 0f, MaxSlow);
        }
    }
}
