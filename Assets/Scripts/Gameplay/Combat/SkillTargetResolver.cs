using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>
    /// Resolves living hostile CharacterVitals targets from an authoritative 2D hitbox.
    /// Characters on the attacker's own team are never returned (no friendly fire).
    /// </summary>
    public static class SkillTargetResolver
    {
        public static CharacterVitals ResolveClosest(
            Vector2 center,
            float radius,
            int layerMask,
            Transform attackerRoot,
            CharacterVitals attackerVitals,
            Collider2D[] buffer)
        {
            if (buffer == null || buffer.Length == 0)
                return null;

            int hitCount = Physics2D.OverlapCircleNonAlloc(center, radius, buffer, layerMask);
            CharacterVitals closestTarget = null;
            float closestDistance = float.PositiveInfinity;

            for (int index = 0; index < hitCount; index++)
            {
                Collider2D hit = buffer[index];
                buffer[index] = null;
                if (!TryGetHostileTarget(hit, attackerRoot, attackerVitals, out CharacterVitals target))
                    continue;

                float distance = (hit.ClosestPoint(center) - center).sqrMagnitude;
                if (distance >= closestDistance)
                    continue;

                closestDistance = distance;
                closestTarget = target;
            }

            return closestTarget;
        }

        /// <summary>
        /// Fills <paramref name="results"/> with distinct hostile targets ordered by distance.
        /// </summary>
        public static int ResolveAll(
            Vector2 center,
            float radius,
            int layerMask,
            Transform attackerRoot,
            CharacterVitals attackerVitals,
            Collider2D[] buffer,
            List<CharacterVitals> results,
            int maxTargets)
        {
            results.Clear();
            if (buffer == null || buffer.Length == 0)
                return 0;

            int hitCount = Physics2D.OverlapCircleNonAlloc(center, radius, buffer, layerMask);
            for (int index = 0; index < hitCount; index++)
            {
                Collider2D hit = buffer[index];
                buffer[index] = null;
                if (TryGetHostileTarget(hit, attackerRoot, attackerVitals, out CharacterVitals target)
                    && !results.Contains(target))
                {
                    results.Add(target);
                }
            }

            results.Sort((left, right) =>
                ((Vector2)left.transform.position - center).sqrMagnitude
                    .CompareTo(((Vector2)right.transform.position - center).sqrMagnitude));
            if (maxTargets > 0 && results.Count > maxTargets)
                results.RemoveRange(maxTargets, results.Count - maxTargets);

            return results.Count;
        }

        public static bool IsHostile(CharacterVitals attacker, CharacterVitals target)
        {
            return attacker == null || target == null || attacker.Team != target.Team;
        }

        private static bool TryGetHostileTarget(
            Collider2D hit,
            Transform attackerRoot,
            CharacterVitals attackerVitals,
            out CharacterVitals target)
        {
            target = null;
            if (hit == null || (attackerRoot != null && hit.transform.IsChildOf(attackerRoot)))
                return false;

            CharacterVitals candidate = hit.GetComponentInParent<CharacterVitals>();
            if (candidate == null
                || candidate == attackerVitals
                || candidate.IsDead
                || !IsHostile(attackerVitals, candidate))
            {
                return false;
            }

            target = candidate;
            return true;
        }
    }
}
