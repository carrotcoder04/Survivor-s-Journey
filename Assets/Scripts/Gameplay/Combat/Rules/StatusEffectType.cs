namespace Gameplay.Combat
{
    /// <summary>
    /// Status effects a skill can put on a target or its caster. Stored as a byte in networked state,
    /// so append new values at the end and give each one a handler (Gameplay.StatusEffectHandlers).
    /// </summary>
    public enum StatusEffectType : byte
    {
        None = 0,
        /// <summary>Move speed x (1 - magnitude).</summary>
        Slow,
        /// <summary>Cannot move, attack or cast.</summary>
        Stun,
        /// <summary>Instant push of magnitude world units away from the hit center.</summary>
        Knockback,
        /// <summary>Instant pull of up to magnitude world units toward the hit center.</summary>
        Pull,
        /// <summary>Enemies must chase and attack the source.</summary>
        Taunt,
        /// <summary>Absorbs damage worth magnitude x the receiver's max health.</summary>
        Shield,
        /// <summary>Incoming damage x (1 - magnitude).</summary>
        DamageReduction,
        /// <summary>Instant heal of magnitude x the receiver's max health.</summary>
        Heal,
        /// <summary>magnitude x the source's skill power as damage per second.</summary>
        DamageOverTime,
        /// <summary>Attack x (1 + magnitude).</summary>
        AttackUp
    }
}
