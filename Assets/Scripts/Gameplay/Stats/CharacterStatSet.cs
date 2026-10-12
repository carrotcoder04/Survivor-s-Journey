using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Stats
{
    /// <summary>
    /// Calculates effective stats from base values and runtime modifiers.
    /// This class has no scene lifecycle and can be reused by UI, combat, or tests.
    /// </summary>
    public sealed class CharacterStatSet
    {
        private readonly ICharacterStatBaseValueProvider _baseValueProvider;
        private readonly Func<CharacterStatId, float> _fallbackProvider;
        private readonly List<CharacterStatModifier> _modifiers = new();
        private readonly Dictionary<CharacterStatId, float> _effectiveValueCache = new();

        public IReadOnlyList<CharacterStatModifier> Modifiers => _modifiers;
        public event Action<CharacterStatId> Changed;

        public CharacterStatSet(
            ICharacterStatBaseValueProvider baseValueProvider,
            Func<CharacterStatId, float> fallbackProvider)
        {
            _baseValueProvider = baseValueProvider;
            _fallbackProvider = fallbackProvider ?? throw new ArgumentNullException(nameof(fallbackProvider));
        }

        public float GetValue(CharacterStatId statId)
        {
            if (_effectiveValueCache.TryGetValue(statId, out float cachedValue))
                return cachedValue;

            float baseValue = GetBaseValue(statId);
            float flatBonus = 0f;
            float additivePercent = 0f;
            float multiplier = 1f;

            foreach (var modifier in _modifiers)
            {
                if (modifier.StatId != statId)
                    continue;

                switch (modifier.Operation)
                {
                    case StatModifierOperation.Flat:
                        flatBonus += modifier.Value;
                        break;
                    case StatModifierOperation.AdditivePercent:
                        additivePercent += modifier.Value;
                        break;
                    case StatModifierOperation.Multiplicative:
                        multiplier *= modifier.Value;
                        break;
                }
            }

            float effectiveValue = Mathf.Max(0f, (baseValue + flatBonus) * (1f + additivePercent) * multiplier);
            _effectiveValueCache[statId] = effectiveValue;
            return effectiveValue;
        }

        public void AddModifier(CharacterStatModifier modifier)
        {
            if (modifier == null)
                throw new ArgumentNullException(nameof(modifier));

            _modifiers.Add(modifier);
            Invalidate(modifier.StatId);
            Changed?.Invoke(modifier.StatId);
        }

        public bool RemoveModifier(CharacterStatModifier modifier)
        {
            if (modifier == null || !_modifiers.Remove(modifier))
                return false;

            Invalidate(modifier.StatId);
            Changed?.Invoke(modifier.StatId);
            return true;
        }

        public int RemoveModifiersFromSource(string sourceId)
        {
            if (string.IsNullOrWhiteSpace(sourceId))
                return 0;

            int removedCount = 0;
            for (int index = _modifiers.Count - 1; index >= 0; index--)
            {
                if (_modifiers[index].SourceId != sourceId)
                    continue;

                var statId = _modifiers[index].StatId;
                _modifiers.RemoveAt(index);
                Invalidate(statId);
                Changed?.Invoke(statId);
                removedCount++;
            }

            return removedCount;
        }

        private float GetBaseValue(CharacterStatId statId)
        {
            if (_baseValueProvider != null
                && _baseValueProvider.TryGetBaseValue(statId, out var profileValue))
                return profileValue;

            return Mathf.Max(0f, _fallbackProvider(statId));
        }

        public void Invalidate(CharacterStatId statId)
        {
            _effectiveValueCache.Remove(statId);
        }

        public void InvalidateAll()
        {
            _effectiveValueCache.Clear();
        }
    }
}
