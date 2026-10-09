using System;
using System.Collections.Generic;
using UnityEngine;

namespace Localizations
{
    [CreateAssetMenu(fileName = "Language", menuName = "Localizations/Language")]
    public class Language : ScriptableObject
    {
        [field: SerializeField] public string Name { get; private set; }
        [field: SerializeField] public LanguageType Type { get; private set; }
        [SerializeField] private List<LocalizationEntry> texts;
        private Dictionary<string, LocalizationEntry> textDict;

        private void EnsureInit()
        {
            if (textDict != null)
            {
                return;
            }

            int count = texts != null ? texts.Count : 0;
            textDict = new Dictionary<string, LocalizationEntry>(count, StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                var entry = texts[i];
                if (entry == null || string.IsNullOrEmpty(entry.Key)) continue;
                if (!textDict.TryAdd(entry.Key, entry))
                {
                    Debug.LogWarning($"[{name}] Trùng key localization: {entry.Key}", this);
                }
            }
        }

        private LocalizationEntry Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            EnsureInit();
            return textDict.TryGetValue(key, out var entry) ? entry : null;
        }

        public string GetText(string key)
        {
            var entry = Find(key);
            return entry != null ? entry.GetText() : string.Empty;
        }

        public string GetText(string key, params object[] args)
        {
            var entry = Find(key);
            return entry != null ? entry.GetFormatText(args) : string.Empty;
        }

        private void OnValidate()
        {
            textDict = null;
            if (texts == null) return;
            for (int i = 0; i < texts.Count; i++)
            {
                texts[i]?.Invalidate();
            }
        }
    }
}
