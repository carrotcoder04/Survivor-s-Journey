using System;
using Gameplay.Combat;
using UnityEngine;

namespace Gameplay
{
    /// <summary>VFX shown on a character while it has a status effect (one prefab per type; empty = none).</summary>
    [CreateAssetMenu(fileName = "StatusEffectVisualCatalog", menuName = "Gameplay/Status Effect Visual Catalog")]
    public sealed class StatusEffectVisualCatalog : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public StatusEffectType type;
            public GameObject prefab;
            [Tooltip("Offset from the character's root.")]
            public Vector3 localPosition;
        }

        [SerializeField] private Entry[] entries = new Entry[0];

        public bool TryGet(StatusEffectType type, out Entry entry)
        {
            foreach (Entry candidate in entries)
            {
                if (candidate.type == type && candidate.prefab != null)
                {
                    entry = candidate;
                    return true;
                }
            }

            entry = default;
            return false;
        }
    }
}
