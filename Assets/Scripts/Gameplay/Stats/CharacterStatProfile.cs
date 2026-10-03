using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Stats
{
    /// <summary>
    /// Data-only character stat profile. Multiple characters can share one profile
    /// and modifiers remain runtime state, so balancing does not require code edits.
    /// </summary>
    [CreateAssetMenu(fileName = "CharacterStatProfile", menuName = "Gameplay/Stats/Character Stat Profile")]
    public sealed class CharacterStatProfile : ScriptableObject, ICharacterStatBaseValueProvider
    {
        [SerializeField] private CharacterStatEntry[] entries = CreateDefaultEntries();

        public bool TryGetBaseValue(CharacterStatId statId, out float value)
        {
            if (entries != null)
            {
                foreach (var entry in entries)
                {
                    if (entry == null || entry.StatId != statId)
                        continue;

                    value = entry.BaseValue;
                    return true;
                }
            }

            value = 0f;
            return false;
        }

        [ContextMenu("Reset To Default Stats")]
        private void ResetToDefaultStats()
        {
            entries = CreateDefaultEntries();
        }

        private void OnValidate()
        {
            if (entries == null)
                entries = Array.Empty<CharacterStatEntry>();

            AddMissingStatEntries();

            for (int index = 0; index < entries.Length; index++)
            {
                var entry = entries[index];
                if (entry == null)
                    continue;

                for (int previousIndex = 0; previousIndex < index; previousIndex++)
                {
                    if (entries[previousIndex] == null || entries[previousIndex].StatId != entry.StatId)
                        continue;

                    Debug.LogWarning(
                        $"[CharacterStatProfile] Duplicate stat '{entry.StatId}' in '{name}'. The first entry is used.",
                        this);
                    break;
                }
            }
        }

        private void AddMissingStatEntries()
        {
            var existingStatIds = new HashSet<CharacterStatId>();
            var updatedEntries = new List<CharacterStatEntry>(entries);

            foreach (var entry in entries)
            {
                if (entry != null)
                    existingStatIds.Add(entry.StatId);
            }

            var statIds = (CharacterStatId[])Enum.GetValues(typeof(CharacterStatId));
            foreach (var statId in statIds)
            {
                if (existingStatIds.Contains(statId))
                    continue;

                updatedEntries.Add(new CharacterStatEntry(statId, CharacterStatDefaults.Get(statId)));
            }

            entries = updatedEntries.ToArray();
        }

        private static CharacterStatEntry[] CreateDefaultEntries()
        {
            var statIds = (CharacterStatId[])Enum.GetValues(typeof(CharacterStatId));
            var result = new CharacterStatEntry[statIds.Length];

            for (int index = 0; index < statIds.Length; index++)
            {
                var statId = statIds[index];
                result[index] = new CharacterStatEntry(statId, CharacterStatDefaults.Get(statId));
            }

            return result;
        }
    }
}
