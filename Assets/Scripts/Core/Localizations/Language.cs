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

                // Giữ lại key có trong asset mà sheet chưa có (ví dụ key mới thêm trong code), để load sheet
                // không xoá mất bản dịch. Muốn bỏ hẳn một key thì xoá trong asset.
                var remoteKeys = new HashSet<string>(texts.Select(x => x.Key), StringComparer.Ordinal);
                var kept = 0;
                if (this.texts != null)
                {
                    foreach (var entry in this.texts)
                    {
                        if (entry == null || string.IsNullOrEmpty(entry.Key) || remoteKeys.Contains(entry.Key)) continue;
                        texts.Add(entry);
                        kept++;
                    }
                }

                this.texts = texts;
                Debug.Log($"Đã load xong {Name} từ remote ({texts.Count - kept} key từ sheet, giữ {kept} key chỉ có trong asset)");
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

        /// <summary>Có câu dịch cho <paramref name="key"/> hay không.</summary>
        public bool Contains(string key) => Find(key) != null;

        /// <summary>Toàn bộ câu dịch, theo thứ tự trong asset.</summary>
        public IReadOnlyList<LocalizationEntry> Entries => texts ?? (IReadOnlyList<LocalizationEntry>)Array.Empty<LocalizationEntry>();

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
            Loc.InvalidateCache();
            if (texts == null) return;
            for (int i = 0; i < texts.Count; i++)
            {
                texts[i]?.Invalidate();
            }
        }
    }
}
