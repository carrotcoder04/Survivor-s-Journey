using System;
using System.Collections.Generic;
using Services;
using UnityEngine;

namespace Localizations
{
    /// <summary>
    /// Truy cập nhanh bản dịch theo ngôn ngữ hiện tại, dùng được ở mọi nơi (không cần kế thừa BaseBehaviour).
    /// Key thiếu ở ngôn ngữ hiện tại thì lấy bản tiếng Việt, thiếu nữa thì trả về chính key để dễ phát hiện.
    /// </summary>
    public static class Loc
    {
        private static Dictionary<string, string> keyByText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            keyByText = null;
        }

        public static LanguageManager Manager
        {
            get
            {
                var services = GameServices.Instance;
                return services != null ? services.LanguageManager : null;
            }
        }

        public static Language Current
        {
            get
            {
                var manager = Manager;
                return manager != null ? manager.Current : null;
            }
        }

        public static LanguageType CurrentType
        {
            get
            {
                var manager = Manager;
                if (manager == null) return LanguageType.Vietnamese;
                manager.EnsureInit();
                return manager.CurrentLanguageType;
            }
        }

        /// <summary>Các ngôn ngữ có bản dịch (asset Language trong LanguageManager).</summary>
        public static IReadOnlyList<Language> Languages
        {
            get
            {
                var manager = Manager;
                return manager != null && manager.Languages != null ? manager.Languages : (IReadOnlyList<Language>)Array.Empty<Language>();
            }
        }

        /// <summary>Đổi ngôn ngữ, lưu vào PlayerPrefs và báo cho mọi chữ đang hiển thị.</summary>
        public static void SetLanguage(LanguageType type)
        {
            var manager = Manager;
            if (manager != null) manager.SetLanguage(type);
        }

        public static string Get(string key)
        {
            return Resolve(Current, key, null);
        }

        public static string Get(string key, params object[] args)
        {
            return Resolve(Current, key, args);
        }

        /// <summary>Như <see cref="Get(string)"/> nhưng trả <paramref name="fallback"/> khi không ngôn ngữ nào có key.</summary>
        public static string GetOr(string key, string fallback)
        {
            var text = Resolve(Current, key, null);
            return ReferenceEquals(text, key) || text == key ? fallback : text;
        }

        internal static string Resolve(Language language, string key, object[] args)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            if (language != null && language.Contains(key))
                return Format(language, key, args);

            var fallback = Find(LanguageType.Vietnamese);
            if (fallback != null && fallback != language && fallback.Contains(key))
                return Format(fallback, key, args);

            return key;
        }

        private static string Format(Language language, string key, object[] args)
        {
            return args == null || args.Length == 0 ? language.GetText(key) : language.GetText(key, args);
        }

        private static Language Find(LanguageType type)
        {
            var languages = Languages;
            for (int i = 0; i < languages.Count; i++)
            {
                var language = languages[i];
                if (language != null && language.Type == type) return language;
            }
            return null;
        }

        /// <summary>
        /// Tìm key có bản dịch (ở bất kỳ ngôn ngữ nào) trùng đúng với <paramref name="text"/>.
        /// Dùng để dịch các chữ cố định đã nằm sẵn trong scene / được dựng bằng code.
        /// </summary>
        public static bool TryFindKey(string text, out string key)
        {
            key = null;
            if (string.IsNullOrEmpty(text)) return false;
            var map = BuildReverseMap();
            return map.TryGetValue(text, out key) || map.TryGetValue(text.Trim(), out key);
        }

        internal static void InvalidateCache()
        {
            keyByText = null;
        }

        private static Dictionary<string, string> BuildReverseMap()
        {
            if (keyByText != null) return keyByText;
            keyByText = new Dictionary<string, string>(512, StringComparer.Ordinal);
            // Tiếng Việt trước: chữ trong scene được viết bằng tiếng Việt, và key khai báo trước được ưu tiên.
            AddLanguage(Find(LanguageType.Vietnamese));
            var languages = Languages;
            for (int i = 0; i < languages.Count; i++)
            {
                if (languages[i] != null && languages[i].Type != LanguageType.Vietnamese)
                    AddLanguage(languages[i]);
            }
            return keyByText;
        }

        private static void AddLanguage(Language language)
        {
            if (language == null) return;
            foreach (var entry in language.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.Key) || string.IsNullOrEmpty(entry.Value)) continue;
                // Câu có tham số ({0}) không phải chữ cố định.
                if (entry.Value.IndexOf('{') >= 0) continue;
                keyByText.TryAdd(entry.Value, entry.Key);
                var trimmed = entry.Value.Trim();
                if (trimmed.Length > 0) keyByText.TryAdd(trimmed, entry.Key);
            }
        }
    }
}
