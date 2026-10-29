using System;
using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>One status effect entry on a SkillDefinition (see StatusEffectType for what magnitude means).</summary>
    [Serializable]
    public struct StatusEffectSpec
    {
        public StatusEffectType type;
        [Min(0f)] public float magnitude;
        [Tooltip("Seconds. Ignored by instant effects (Knockback, Pull, Heal).")]
        [Min(0f)] public float duration;

        public StatusEffectSpec(StatusEffectType type, float magnitude, float duration)
        {
            this.type = type;
            this.magnitude = magnitude;
            this.duration = duration;
        }
    }
}
