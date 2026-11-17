using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Tracks elapsed time for one cooldown. It does not know which skill owns it.
    /// </summary>
    public sealed class CooldownTimer
    {
        public float Remaining { get; private set; }
        public bool IsReady => Remaining <= 0f;

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f)
                return;

            Remaining = Mathf.Max(0f, Remaining - deltaTime);
        }

        public void Start(float duration)
        {
            Remaining = Mathf.Max(0f, duration);
        }

        public void Reset()
        {
            Remaining = 0f;
        }
    }
}
