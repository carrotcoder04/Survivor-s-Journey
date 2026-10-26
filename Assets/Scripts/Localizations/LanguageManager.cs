using System;
using System.Collections.Generic;
using Localizations.Components;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Localizations
{
    [CreateAssetMenu(fileName = "LanguageManager", menuName = "Localizations/LanguageManager")]
    public class LanguageManager : ScriptableObject
    {
        [field: SerializeField] public List<Language> Languages { get; private set; }
        [field: SerializeField] public LanguageType CurrentLanguageType { get; private set; }
        [SerializeField] private string languageTypeKey;
        public event Action<Language> OnLanguageChanged;
        private Language current;
        public Language Current
        {
            get
            {
                EnsureInit();
                return current;
            }
        }
        private bool isInitialize;
        [NonSerialized] private readonly List<LocalizedTextBase> localizedTexts = new List<LocalizedTextBase>(128);

        [Button]
        public void LoadRemoteTexts()
        {
            foreach (var language in Languages)
            {
                language.LoadRemoteTexts();
            }
        }

        public void EnsureInit()
        {
            if (isInitialize) return;
            isInitialize = true;
            var type = (LanguageType)PlayerPrefs.GetInt(languageTypeKey, (int)LanguageType.Vietnamese);
            ApplyLanguage(type);
        }

        public void SetLanguage(LanguageType type)
        {
            isInitialize = true;
            if (current != null && CurrentLanguageType == type) return;
            PlayerPrefs.SetInt(languageTypeKey, (int)type);
            ApplyLanguage(type);
        }

        private void ApplyLanguage(LanguageType type)
        {
            CurrentLanguageType = type;
            current = FindLanguage(type);
            for (int i = 0; i < localizedTexts.Count; i++)
            {
                localizedTexts[i].NotifyLanguageChanged(current);
            }
            OnLanguageChanged?.Invoke(current);
        }

        private Language FindLanguage(LanguageType type)
        {
            if (Languages == null) return null;
            for (int i = 0; i < Languages.Count; i++)
            {
                var language = Languages[i];
                if (language != null && language.Type == type) return language;
            }
            return null;
        }

        internal void Register(LocalizedTextBase text)
        {
            if (text.RegistryIndex >= 0) return;
            text.RegistryIndex = localizedTexts.Count;
            localizedTexts.Add(text);
        }

        internal void Unregister(LocalizedTextBase text)
        {
            int index = text.RegistryIndex;
            text.RegistryIndex = -1;
            if (index < 0 || index >= localizedTexts.Count || !ReferenceEquals(localizedTexts[index], text)) return;
            int last = localizedTexts.Count - 1;
            if (index != last)
            {
                var moved = localizedTexts[last];
                localizedTexts[index] = moved;
                moved.RegistryIndex = index;
            }
            localizedTexts.RemoveAt(last);
        }
    }
}
