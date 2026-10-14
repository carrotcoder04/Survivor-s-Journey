using System;
using UnityEngine;

namespace Gameplay.Resources
{
    /// <summary>
    /// Stores one mutable resource and its max value. It knows nothing about
    /// networking, characters, or whether it represents HP or MP.
    /// </summary>
    public sealed class CharacterResourcePool : ICharacterResourceReader
    {
        public float Maximum { get; private set; }
        public float Current { get; private set; }
        public float Ratio => Maximum <= 0f ? 0f : Current / Maximum;
        public bool IsEmpty => Current <= 0f;

        public event Action<float, float> Changed;

        public CharacterResourcePool(float maximum)
        {
            Maximum = IsFinite(maximum) ? Mathf.Max(0f, maximum) : 0f;
            Current = Maximum;
        }

        public void SetMaximum(float maximum)
        {
            if (!IsFinite(maximum))
                return;

            Maximum = Mathf.Max(0f, maximum);
            if (Current > Maximum)
                SetCurrent(Maximum);
        }

        public bool TryConsume(float amount)
        {
            if (!IsFinite(amount) || amount < 0f || Current < amount)
                return false;

            SetCurrent(Current - amount);
            return true;
        }

        public float Decrease(float amount)
        {
            if (!IsFinite(amount) || amount <= 0f)
                return 0f;

            float decreasedAmount = Mathf.Min(amount, Current);
            SetCurrent(Current - decreasedAmount);
            return decreasedAmount;
        }

        public float Restore(float amount)
        {
            if (!IsFinite(amount) || amount <= 0f)
                return 0f;

            float restoredAmount = Mathf.Min(amount, Maximum - Current);
            if (restoredAmount <= 0f)
                return 0f;

            SetCurrent(Current + restoredAmount);
            return restoredAmount;
        }

        public float Fill()
        {
            return Restore(Maximum);
        }

        public void SetCurrent(float value)
        {
            if (!IsFinite(value))
                return;

            float nextValue = Mathf.Clamp(value, 0f, Maximum);
            float previousValue = Current;
            Current = nextValue;

            if (!Mathf.Approximately(previousValue, nextValue))
                Changed?.Invoke(previousValue, nextValue);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
