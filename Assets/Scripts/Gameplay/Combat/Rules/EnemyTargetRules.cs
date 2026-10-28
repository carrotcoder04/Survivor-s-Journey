using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>
    /// Defend-core targeting: enemies walk to the core, but turn on a living player that comes
    /// within their aggro radius.
    /// </summary>
    public static class EnemyTargetRules
    {
        public const int CoreTarget = -1;
        public const int NoTarget = -2;

        /// <returns>Index of the closest player inside <paramref name="aggroRadius"/>, else
        /// <see cref="CoreTarget"/> while the core lives, else <see cref="NoTarget"/>.</returns>
        public static int ChooseTarget(
            Vector2 enemy,
            Vector2 core,
            bool coreAlive,
            IReadOnlyList<Vector2> livingPlayers,
            float aggroRadius)
        {
            int closest = NoTarget;
            float closestDistance = aggroRadius * aggroRadius;
            if (livingPlayers != null)
            {
                for (int index = 0; index < livingPlayers.Count; index++)
                {
                    float distance = (livingPlayers[index] - enemy).sqrMagnitude;
                    if (distance > closestDistance)
                        continue;

                    closestDistance = distance;
                    closest = index;
                }
            }

            if (closest != NoTarget)
                return closest;

            return coreAlive ? CoreTarget : NoTarget;
        }
    }
}
