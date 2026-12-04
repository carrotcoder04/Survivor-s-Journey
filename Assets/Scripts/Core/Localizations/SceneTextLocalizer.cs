using System.Collections.Generic;
using Localizations.Components;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Localizations
{
    /// <summary>
    /// Dịch các chữ cố định (nhãn nút, tiêu đề...) đã dựng sẵn bằng tiếng Việt trong scene mà không cần gắn
    /// LocalizedText bằng tay: khi scene load, mỗi Text / TMP_Text có nội dung trùng một câu trong file ngôn ngữ
    /// sẽ được đổi sang ngôn ngữ hiện tại, và đổi tiếp mỗi khi người chơi đổi ngôn ngữ.
    /// Nếu code đã ghi chữ khác vào (ví dụ dòng trạng thái), chữ đó được để nguyên: code tự lo phần của nó.
    /// UI dựng bằng code sau khi scene load thì gọi <see cref="Localize"/> cho gốc của nó.
    /// </summary>
    public static class SceneTextLocalizer
    {
        private sealed class Entry
        {
            public Object Target;
            public string Key;
            public string Applied;
        }

        private static readonly List<Entry> Entries = new List<Entry>(256);
        private static readonly HashSet<int> Tracked = new HashSet<int>();
        private static LanguageManager hookedManager;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Entries.Clear();
            Tracked.Clear();
            if (hookedManager != null) hookedManager.OnLanguageChanged -= HandleLanguageChanged;
            hookedManager = null;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Purge();
            foreach (var root in scene.GetRootGameObjects())
                Localize(root);
        }

        /// <summary>Dịch (và theo dõi) mọi chữ cố định bên dưới <paramref name="root"/>, kể cả object đang ẩn.</summary>
        public static void Localize(GameObject root)
        {
            if (root == null || !EnsureHooked()) return;

            foreach (var text in root.GetComponentsInChildren<Text>(true))
            {
                if (IsInputContent(text)) continue;
                Track(text, text.text);
            }

            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (IsInputContent(text)) continue;
                Track(text, text.text);
            }
        }

        private static bool EnsureHooked()
        {
            var manager = Loc.Manager;
            if (manager == null) return false;
            if (hookedManager != manager)
            {
                if (hookedManager != null) hookedManager.OnLanguageChanged -= HandleLanguageChanged;
                hookedManager = manager;
                manager.OnLanguageChanged += HandleLanguageChanged;
            }
            return true;
        }

        private static void Track(Component target, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            // Đã có LocalizedText riêng thì để component đó lo.
            if (target.GetComponent<LocalizedTextBase>() != null) return;
            if (Tracked.Contains(target.GetInstanceID())) return;
            if (!Loc.TryFindKey(text, out var key)) return;

            Tracked.Add(target.GetInstanceID());
            var value = Loc.Get(key);
            SetText(target, value);
            Entries.Add(new Entry { Target = target, Key = key, Applied = value });
        }

        private static void HandleLanguageChanged(Language language)
        {
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                var entry = Entries[i];
                if (entry.Target == null)
                {
                    Entries.RemoveAt(i);
                    continue;
                }

                // Code đã ghi đè chữ này: không đụng vào.
                if (GetText(entry.Target) != entry.Applied) continue;
                var value = Loc.Get(entry.Key);
                SetText(entry.Target, value);
                entry.Applied = value;
            }
        }

        private static void Purge()
        {
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                if (Entries[i].Target == null) Entries.RemoveAt(i);
            }

            Tracked.Clear();
            foreach (var entry in Entries)
                Tracked.Add(entry.Target.GetInstanceID());
        }

        private static string GetText(Object target)
        {
            if (target is Text text) return text.text;
            if (target is TMP_Text tmp) return tmp.text;
            return null;
        }

        private static void SetText(Object target, string value)
        {
            if (target is Text text)
            {
                if (text.text != value) text.text = value;
            }
            else if (target is TMP_Text tmp)
            {
                if (tmp.text != value) tmp.text = value;
            }
        }

        /// <summary>Chữ người chơi gõ trong ô nhập (không phải placeholder) thì không dịch.</summary>
        private static bool IsInputContent(Text text)
        {
            var input = text.GetComponentInParent<InputField>(true);
            return input != null && input.textComponent == text;
        }

        private static bool IsInputContent(TMP_Text text)
        {
            var input = text.GetComponentInParent<TMP_InputField>(true);
            return input != null && input.textComponent == text;
        }
    }
}
