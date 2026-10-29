using Gameplay.Combat;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Behaviour of one StatusEffectType on the server. Add a new effect by adding an enum value and one
    /// handler, then registering it in <see cref="StatusEffectHandlers"/>; CharacterStatus stays unchanged.
    /// </summary>
    public interface IStatusEffectHandler
    {
        StatusEffectType Type { get; }

        /// <summary>Once, when the effect is applied (or refreshed). Instant effects only get this call.</summary>
        void OnApply(CharacterStatus status, ref CharacterStatus.StatusEntry entry, StatusEffectSpec spec, Vector2 hitCenter, float sourceSkillPower);

        /// <summary>Every server tick while the effect is active.</summary>
        void OnTick(CharacterStatus status, ref CharacterStatus.StatusEntry entry, float deltaTime);
    }
}
