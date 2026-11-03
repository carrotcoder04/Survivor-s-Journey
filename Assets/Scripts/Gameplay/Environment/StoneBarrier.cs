using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Environment
{
    /// <summary>
    /// A wall that enemies cannot walk or strike through (the Tank's stone wall summon). The box is centered on the
    /// object: local X is its thickness (the cast aim), local Y its length. Enemies are server-simulated and ask
    /// <see cref="TryResolveMove"/> / <see cref="BlocksLine"/>; players and their skills ignore it.
    /// </summary>
    public sealed class StoneBarrier : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float thickness = 0.16f;
        [SerializeField, Min(0.01f)] private float length = 0.22f;

        private static readonly List<StoneBarrier> Active = new List<StoneBarrier>();

        private void OnEnable() => Active.Add(this);

        private void OnDisable() => Active.Remove(this);

        /// <summary>
        /// Moves a body of <paramref name="radius"/> from <paramref name="from"/> toward <paramref name="to"/>; at a wall it
        /// slides along it, or stays put when even the slide is blocked.
        /// </summary>
        public static Vector2 TryResolveMove(Vector2 from, Vector2 to, float radius)
        {
            StoneBarrier blocker = FindBlocker(from, to, radius);
            if (blocker == null)
                return to;

            Vector2 along = blocker.transform.up;
            Vector2 slide = from + along * Vector2.Dot(to - from, along);
            return FindBlocker(from, slide, radius) == null ? slide : from;
        }

        /// <summary>True when a wall stands between the two points (a strike across it misses).</summary>
        public static bool BlocksLine(Vector2 from, Vector2 to)
        {
            return FindBlocker(from, to, 0f) != null;
        }

        private static StoneBarrier FindBlocker(Vector2 from, Vector2 to, float radius)
        {
            foreach (StoneBarrier barrier in Active)
            {
                if (barrier != null && barrier.Intersects(from, to, radius))
                    return barrier;
            }

            return null;
        }

        /// <summary>Segment against the box grown by <paramref name="radius"/>, in the wall's own space (slab test).</summary>
        private bool Intersects(Vector2 from, Vector2 to, float radius)
        {
            Vector2 a = transform.InverseTransformPoint(from);
            Vector2 b = transform.InverseTransformPoint(to);
            Vector2 half = new Vector2(thickness * 0.5f + radius, length * 0.5f + radius);
            // A body caught inside when the wall rose may walk out.
            if (Mathf.Abs(a.x) <= half.x && Mathf.Abs(a.y) <= half.y)
                return false;

            Vector2 delta = b - a;
            float enter = 0f;
            float exit = 1f;
            for (int axis = 0; axis < 2; axis++)
            {
                if (Mathf.Abs(delta[axis]) < 1e-6f)
                {
                    if (Mathf.Abs(a[axis]) > half[axis])
                        return false;
                    continue;
                }

                float t1 = (-half[axis] - a[axis]) / delta[axis];
                float t2 = (half[axis] - a[axis]) / delta[axis];
                enter = Mathf.Max(enter, Mathf.Min(t1, t2));
                exit = Mathf.Min(exit, Mathf.Max(t1, t2));
                if (enter > exit)
                    return false;
            }

            return true;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.8f, 0.6f, 0.3f, 0.8f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(thickness, length, 0f));
        }
    }
}
