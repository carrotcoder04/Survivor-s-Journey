using System;
using System.Collections.Generic;
using System.Linq;
using Services;
using Sirenix.OdinInspector;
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
        /// <summary>gid của tab trong Google Sheet chứa bản dịch của ngôn ngữ này (số sau #gid= trên link).</summary>
        [field: SerializeField]
        public int GId { get; private set; }

        [Button]
        public async void LoadRemoteTexts()
        {
            try
            {
                var data = await GoogleSheetLoader.GetStringAsync(GId);
                // Cột 0 là key, cột 1 là text; dòng đầu là tiêu đề. Text có thể chứa dấu phẩy, xuống dòng, dấu "
                // nên phải đọc đúng CSV, không split theo "," / "\n".
                var texts = new List<LocalizationEntry>();
                foreach (var row in CsvParser.Parse(data).Skip(1))
                {
                    var key = row.Count > 0 ? row[0].Trim() : string.Empty;
                    if (key.Length == 0)
                    {
                        continue;
                    }

                    if (row.Count < 2)
                    {
                        Debug.LogWarning($"[{Name}] Dòng localization thiếu text: {key}", this);
                        continue;
                    }

                    texts.Add(new LocalizationEntry(key, row[1]));
                }

                this.texts = texts;
                Debug.Log($"Đã load xong {Name} từ remote ({texts.Count} key)");
            }
            catch (Exception e)
            {
                Debug.LogError(e);
            }
            finally
            {
                OnValidate();
#if UNITY_EDITOR
                // Gán sau await nên Inspector không tự đánh dấu thay đổi: không SetDirty thì không lưu vào asset.
                UnityEditor.EditorUtility.SetDirty(this);
#endif
            }
        }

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
