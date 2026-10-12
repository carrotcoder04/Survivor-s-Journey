using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>
    /// Resolves one living CharacterVitals target from an authoritative 2D hitbox.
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
                if (hit == null || (attackerRoot != null && hit.transform.IsChildOf(attackerRoot)))
                    continue;

                CharacterVitals target = hit.GetComponentInParent<CharacterVitals>();
                if (target == null || target == attackerVitals || target.IsDead)
                    continue;

                float distance = (hit.ClosestPoint(center) - center).sqrMagnitude;
                if (distance >= closestDistance)
                    continue;

                closestDistance = distance;
                closestTarget = target;
            }

            return closestTarget;
        }
    }
}
