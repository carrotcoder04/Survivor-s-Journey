using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>
    /// Immutable result of one damage calculation.
    /// </summary>
    public readonly struct DamageResult
    {
        public float Amount { get; }
        public bool IsCritical { get; }

        public DamageResult(float amount, bool isCritical)
        {
            Amount = Mathf.Max(0f, amount);
            IsCritical = isCritical;
        }
    }
}
