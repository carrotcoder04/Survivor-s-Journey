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

        /// <summary>
        /// <paramref name="current"/> turned toward <paramref name="target"/> by at most <paramref name="maxDegrees"/>, its
        /// length moving to the target's in step (ground skills use the length as distance). A zero current snaps.
        /// </summary>
        public static Vector2 TurnToward(Vector2 current, Vector2 target, float maxDegrees)
        {
            if (current.sqrMagnitude < 0.000001f || target.sqrMagnitude < 0.000001f)
                return target;

            float angle = Vector2.SignedAngle(current, target);
            if (Mathf.Abs(angle) <= maxDegrees)
                return target;

            float step = Mathf.Sign(angle) * maxDegrees;
            float length = Mathf.Lerp(current.magnitude, target.magnitude, maxDegrees / Mathf.Abs(angle));
            return (Vector2)(Quaternion.Euler(0f, 0f, step) * current.normalized) * length;
        }

        /// <summary>Unit move toward the target while it is farther than <paramref name="reach"/>; zero once in reach.</summary>
        public static Vector2 ChaseMove(Vector2 toTarget, float reach)
        {
            return toTarget.sqrMagnitude > reach * reach ? toTarget.normalized : Vector2.zero;
        }
    }
}
