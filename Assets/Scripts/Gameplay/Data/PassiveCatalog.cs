using System;
using Gameplay.Stats;
using UnityEngine;

namespace Gameplay.Data
{
    /// <summary>One stat change a passive gives per stack.</summary>
    [Serializable]
    public sealed class PassiveModifier
    {
        public CharacterStatId stat;
        public StatModifierOperation operation = StatModifierOperation.Flat;
        [Tooltip("Per stack. Flat: same unit as the stat (0.05 = 5% for rates). Additive Percent: 0.1 = +10%.")]
        public float value;
    }

    /// <summary>A passive a player can pick when the team levels up; stacks up to Max Stacks.</summary>
    [Serializable]
    public sealed class PassiveDefinition
    {
        public string displayName;
        [TextArea(2, 3)] public string description;
        public Sprite icon;
        [Min(1)] public int maxStacks = 5;
        public PassiveModifier[] modifiers = Array.Empty<PassiveModifier>();
    }

    /// <summary>
    /// Every passive offered on level-up during a run. The index in the list is the passive's id on the network,
    /// so append new passives at the end and do not reorder. Referenced by MatchConfig (same asset on every peer).
    /// </summary>
    [CreateAssetMenu(fileName = "PassiveCatalog", menuName = "Gameplay/Passive Catalog")]
    public sealed class PassiveCatalog : ScriptableObject
    {
        /// <summary>Network capacity (PlayerProgression stores one stack count per passive).</summary>
        public const int MaxPassives = 16;

        [SerializeField] private PassiveDefinition[] passives = Array.Empty<PassiveDefinition>();

        public int Count => Mathf.Min(passives?.Length ?? 0, MaxPassives);

        public PassiveDefinition Get(int id) => id >= 0 && id < Count ? passives[id] : null;

        private void OnValidate()
        {
            if (passives != null && passives.Length > MaxPassives)
                Debug.LogWarning($"{name}: only the first {MaxPassives} passives are used.", this);
        }
    }
}
