using System;

namespace Gameplay.Stats
{
    /// <summary>
    /// Runtime-only stat modifier. Keep a reference to remove a temporary buff later.
    /// AdditivePercent uses decimal values, while Multiplicative uses factors such as 1.1.
    /// </summary>
    public sealed class CharacterStatModifier
    {
        public CharacterStatId StatId { get; }
        public float Value { get; }
        public StatModifierOperation Operation { get; }
        public string SourceId { get; }

        public CharacterStatModifier(
            CharacterStatId statId,
            float value,
            StatModifierOperation operation,
            string sourceId = null)
        {
            StatId = statId;
            Value = IsFinite(value) ? value : 0f;
            Operation = operation;
            SourceId = string.IsNullOrWhiteSpace(sourceId)
                ? Guid.NewGuid().ToString("N")
                : sourceId;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
