using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>Pure math of the on-screen movement joystick (MoveJoystickView).</summary>
    public static class MoveJoystickRules
    {
        /// <summary>
        /// Drag offset from the joystick center (screen units) to a move vector: zero inside the dead zone
        /// (fraction of the radius), otherwise direction x strength clamped to length 1.
        /// </summary>
        public static Vector2 ToMove(Vector2 offset, float radius, float deadZone)
        {
            if (radius <= 0f)
                return Vector2.zero;

            Vector2 move = Vector2.ClampMagnitude(offset / radius, 1f);
            return move.magnitude <= deadZone ? Vector2.zero : move;
        }

        /// <summary>Where the knob is drawn: the drag offset, kept inside the base radius.</summary>
        public static Vector2 KnobOffset(Vector2 offset, float radius)
        {
            return Vector2.ClampMagnitude(offset, Mathf.Max(0f, radius));
        }
    }
}
