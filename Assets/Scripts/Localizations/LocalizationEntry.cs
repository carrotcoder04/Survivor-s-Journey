using System;
using UnityEngine;

namespace Localizations
{
    [Serializable]
    public class LocalizationEntry
    {
        public LocalizationEntry(string key, string value)
        {
            Key = key;
            Value = value;
        }

        [field: SerializeField] public string Key { get; private set; }
        [field: SerializeField] public string Value { get; private set; }

        // Phân tích format một lần để runtime không phải gọi string.Format
        // cho câu không có tham số và không phải bắt FormatException.
        [NonSerialized] private bool isParsed;
        [NonSerialized] private bool isValidFormat;
        [NonSerialized] private int argCount;
        [NonSerialized] private string plainText;

        /// <summary>Text không cần format, không cấp phát.</summary>
        public string GetText()
        {
            EnsureParsed();
            return plainText;
        }

        public string GetFormatText(params object[] args)
        {
            EnsureParsed();
            if (!isValidFormat || argCount == 0) return plainText;
            if (args == null || args.Length < argCount) return Value;
            return string.Format(Value, args);
        }

        internal void Invalidate()
        {
            isParsed = false;
        }

        private void EnsureParsed()
        {
            if (isParsed) return;
            isParsed = true;
            var value = Value ?? string.Empty;
            isValidFormat = TryParseFormat(value, out argCount, out var hasEscapedBraces);
            plainText = isValidFormat && argCount == 0 && hasEscapedBraces
                ? value.Replace("{{", "{").Replace("}}", "}")
                : value;
        }

        private static bool TryParseFormat(string format, out int count, out bool hasEscapedBraces)
        {
            count = 0;
            hasEscapedBraces = false;
            for (int i = 0; i < format.Length; i++)
            {
                char c = format[i];
                if (c == '{')
                {
                    if (i + 1 < format.Length && format[i + 1] == '{')
                    {
                        hasEscapedBraces = true;
                        i++;
                        continue;
                    }

                    int j = i + 1;
                    int index = 0;
                    int digits = 0;
                    while (j < format.Length && format[j] >= '0' && format[j] <= '9')
                    {
                        index = index * 10 + (format[j] - '0');
                        j++;
                        digits++;
                    }
                    if (digits == 0) return false;

                    // Bỏ qua phần alignment/format tới dấu '}' đóng.
                    while (j < format.Length && format[j] != '}')
                    {
                        if (format[j] == '{') return false;
                        j++;
                    }
                    if (j >= format.Length) return false;

                    if (index + 1 > count) count = index + 1;
                    i = j;
                }
                else if (c == '}')
                {
                    if (i + 1 < format.Length && format[i + 1] == '}')
                    {
                        hasEscapedBraces = true;
                        i++;
                        continue;
                    }
                    return false;
                }
            }
            return true;
        }
    }
}
