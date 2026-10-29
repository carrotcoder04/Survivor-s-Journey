using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>
    /// Engine-light geometry for skill hit shapes (cone, line, bounce). The server's shape classes
    /// call these with world positions; everything here is pure and unit tested.
    /// </summary>
    public static class SkillShapeRules
    {
        /// <summary>Point within <paramref name="radius"/> of origin and within half the angle of forward.</summary>
        public static bool IsInCone(Vector2 origin, Vector2 forward, Vector2 point, float radius, float angleDegrees)
        {
            Vector2 offset = point - origin;
            if (offset.sqrMagnitude > radius * radius)
                return false;

            if (offset.sqrMagnitude < 0.000001f)
                return true;

            Vector2 direction = forward.sqrMagnitude > 0.000001f ? forward.normalized : Vector2.right;
            return Vector2.Angle(direction, offset) <= angleDegrees * 0.5f;
        }

        /// <summary>Point inside the strip that starts at origin and runs <paramref name="length"/> along direction.</summary>
        public static bool IsInLine(Vector2 origin, Vector2 direction, Vector2 point, float length, float width)
        {
            Vector2 axis = direction.sqrMagnitude > 0.000001f ? direction.normalized : Vector2.right;
            Vector2 offset = point - origin;
            float along = Vector2.Dot(offset, axis);
            if (along < 0f || along > length)
                return false;

            float across = Mathf.Abs(offset.x * axis.y - offset.y * axis.x);
            return across <= width * 0.5f;
        }

        /// <returns>Index of the closest candidate not yet hit within <paramref name="radius"/>, or -1.</returns>
        public static int NextBounceTarget(
            Vector2 from,
            IReadOnlyList<Vector2> candidates,
            IReadOnlyList<bool> alreadyHit,
            float radius)
        {
            int best = -1;
            float bestDistance = radius * radius;
            for (int index = 0; index < candidates.Count; index++)
            {
                if (alreadyHit != null && index < alreadyHit.Count && alreadyHit[index])
                    continue;

                float distance = (candidates[index] - from).sqrMagnitude;
                if (distance > bestDistance)
                    continue;

                bestDistance = distance;
                best = index;
            }

            return best;
        }
    }
}
