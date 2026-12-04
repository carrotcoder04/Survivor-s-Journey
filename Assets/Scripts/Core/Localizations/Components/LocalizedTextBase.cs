using System;
using System.Collections.Generic;
using Base;
using UnityEngine;
using UnityEngine.UI;

namespace Localizations.Components
{
    public abstract class LocalizedTextBase : BaseBehaviour
    {
        [field: SerializeField] public string Key { get; protected set; }
        [field: SerializeField] public string[] Args { get; protected set; }
        public abstract MaskableGraphic Graphic { get; }

        [NonSerialized] internal int RegistryIndex = -1;
        // Tham số runtime từ SetKeyAndFormat, ưu tiên hơn Args serialize. Buffer được tái sử dụng.
        [NonSerialized] private object[] formatArgs;
        [NonSerialized] private LanguageManager registeredManager;
        [NonSerialized] private Language renderedLanguage;
        [NonSerialized] private bool isDirty = true;

        protected void OnValidate()
        {
            isDirty = true;
            Refresh();
        }

        protected virtual void OnEnable()
        {
            registeredManager = ResolveManager();
            if (registeredManager != null)
            {
                registeredManager.Register(this);
            }
            Refresh();
        }

        protected virtual void OnDisable()
        {
            if (registeredManager is not null)
            {
                registeredManager.Unregister(this);
            }
            registeredManager = null;
        }

        internal void NotifyLanguageChanged(Language language) => OnLanguageChanged(language);

        protected virtual void OnLanguageChanged(Language language)
        {
            Refresh();
        }

        public void SetKey(string key)
        {
            if (!string.Equals(Key, key, StringComparison.Ordinal))
            {
                Key = key;
                isDirty = true;
            }
            Refresh();
        }

        public void SetColor(Color color) => Graphic.color = color;

        public void SetFormat(string[] args)
        {
            // Cùng tham chiếu mảng có thể đã bị sửa nội dung nên vẫn coi là thay đổi.
            if (formatArgs != null || ReferenceEquals(Args, args) || !ArgsEqual(Args, args))
            {
                Args = args;
                formatArgs = null;
                isDirty = true;
            }
            Refresh();
        }

        public void SetKeyAndFormat(string key, params object[] args)
        {
            int length = args?.Length ?? 0;
            if (!string.Equals(Key, key, StringComparison.Ordinal) || !BufferEquals(args, length))
            {
                Key = key;
                var buffer = GetBuffer(length);
                if (length > 0) Array.Copy(args, buffer, length);
                isDirty = true;
            }
            Refresh();
        }

        // Overload generic: không cấp phát mảng params, và không boxing khi giá trị không đổi.
        public void SetKeyAndFormat<T1>(string key, T1 arg1)
        {
            if (!IsSameKey(key, 1) || !Same(0, arg1))
            {
                Key = key;
                var buffer = GetBuffer(1);
                buffer[0] = arg1;
                isDirty = true;
            }
            Refresh();
        }

        public void SetKeyAndFormat<T1, T2>(string key, T1 arg1, T2 arg2)
        {
            if (!IsSameKey(key, 2) || !Same(0, arg1) || !Same(1, arg2))
            {
                Key = key;
                var buffer = GetBuffer(2);
                buffer[0] = arg1;
                buffer[1] = arg2;
                isDirty = true;
            }
            Refresh();
        }

        public void SetKeyAndFormat<T1, T2, T3>(string key, T1 arg1, T2 arg2, T3 arg3)
        {
            if (!IsSameKey(key, 3) || !Same(0, arg1) || !Same(1, arg2) || !Same(2, arg3))
            {
                Key = key;
                var buffer = GetBuffer(3);
                buffer[0] = arg1;
                buffer[1] = arg2;
                buffer[2] = arg3;
                isDirty = true;
            }
            Refresh();
        }

        /// <summary>Bắt buộc format lại, ví dụ khi tham số là object có ToString thay đổi.</summary>
        public void ForceRefresh()
        {
            isDirty = true;
            Refresh();
        }

        public virtual string GetText()
        {
            var language = ResolveLanguage();
            if (language == null) return string.Empty;
            // Qua Loc để key thiếu ở ngôn ngữ hiện tại vẫn hiện bản tiếng Việt.
            return Loc.Resolve(language, Key, formatArgs ?? Args);
        }

        protected virtual void Refresh()
        {
            var language = ResolveLanguage();
            if (!isDirty && language == renderedLanguage) return;
            renderedLanguage = language;
            isDirty = false;
            SetText(GetText());
        }

        protected abstract void SetText(string text);

        private static LanguageManager ResolveManager()
        {
            var services = GameServices;
            return services != null ? services.LanguageManager : null;
        }

        private static Language ResolveLanguage()
        {
            var manager = ResolveManager();
            return manager != null ? manager.Current : null;
        }

        private object[] GetBuffer(int length)
        {
            if (formatArgs == null || formatArgs.Length != length)
            {
                formatArgs = length == 0 ? Array.Empty<object>() : new object[length];
            }
            return formatArgs;
        }

        private bool IsSameKey(string key, int length)
        {
            return formatArgs != null && formatArgs.Length == length && string.Equals(Key, key, StringComparison.Ordinal);
        }

        private bool Same<T>(int index, T value)
        {
            var previous = formatArgs[index];
            if (previous == null) return value == null;
            return previous is T typed && EqualityComparer<T>.Default.Equals(typed, value);
        }

        private bool BufferEquals(object[] args, int length)
        {
            if (formatArgs == null || formatArgs.Length != length) return false;
            for (int i = 0; i < length; i++)
            {
                if (!Equals(formatArgs[i], args[i])) return false;
            }
            return true;
        }

        private static bool ArgsEqual(string[] a, string[] b)
        {
            int lengthA = a?.Length ?? 0;
            int lengthB = b?.Length ?? 0;
            if (lengthA != lengthB) return false;
            for (int i = 0; i < lengthA; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            }
            return true;
        }
    }
}
