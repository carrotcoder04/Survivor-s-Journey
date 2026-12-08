using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>Pure decisions of the client-side auto battle (AutoBattle): which skill to press and how to aim it.</summary>
    public static class AutoBattleRules
    {
        /// <summary>Highest castable skill slot (Ultimate first), never the basic attack at index 0; -1 when none.</summary>
        public static int ChooseSkillSlot(IReadOnlyList<bool> castable)
        {
            for (int slot = castable.Count - 1; slot >= 1; slot--)
            {
                if (castable[slot])
                    return slot;
            }

            return -1;
        }

        /// <summary>
        /// Aim input toward a target <paramref name="toTarget"/> away: a unit direction, or for ground-targeted
        /// skills (<paramref name="groundRange"/> > 0) the distance as a 0..1 fraction of that range.
        /// </summary>
        public static Vector2 AimToward(Vector2 toTarget, float groundRange)
        {
            if (toTarget.sqrMagnitude < 0.000001f)
                return Vector2.right;

            return groundRange > 0f ? Vector2.ClampMagnitude(toTarget / groundRange, 1f) : toTarget.normalized;
        }

        /// <summary>Unit move toward the target while it is farther than <paramref name="reach"/>; zero once in reach.</summary>
        public static Vector2 ChaseMove(Vector2 toTarget, float reach)
        {
            return toTarget.sqrMagnitude > reach * reach ? toTarget.normalized : Vector2.zero;
        }
    }
}
