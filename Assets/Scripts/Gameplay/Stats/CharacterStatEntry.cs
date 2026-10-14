using System;
using UnityEngine;

namespace Gameplay.Stats
{
    /// <summary>
    /// One editable base value in a character stat profile.
    /// Percentage stats use decimal values: 0.25 means 25%.
    /// </summary>
    [Serializable]
    public sealed class CharacterStatEntry
    {
        [SerializeField] private CharacterStatId statId;
        [Tooltip("Crit Rate and Cooldown Reduction use decimal values; 0.25 means 25%.")]
        [SerializeField, Min(0f)] private float baseValue;

        public CharacterStatId StatId => statId;
        public float BaseValue => Mathf.Max(0f, baseValue);

        public CharacterStatEntry()
        {
        }

        public CharacterStatEntry(CharacterStatId statId, float baseValue)
        {
            this.statId = statId;
            this.baseValue = Mathf.Max(0f, baseValue);
        }
    }
}
