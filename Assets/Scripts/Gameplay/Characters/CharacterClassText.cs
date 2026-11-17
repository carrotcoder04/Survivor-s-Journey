using Data.Models;
using Localizations;
using Services;

namespace Gameplay
{
    /// <summary>Tên hiển thị của hệ nhân vật theo ngôn ngữ hiện tại.</summary>
    public static class CharacterClassText
    {
        public static string Get(CharacterClass characterClass)
        {
            string key;
            switch (characterClass)
            {
                case CharacterClass.Mage:
                    key = TextKeys.ClassMage;
                    break;
                case CharacterClass.Marksman:
                    key = TextKeys.ClassMarksman;
                    break;
                case CharacterClass.Fighter:
                    key = TextKeys.ClassFighter;
                    break;
                case CharacterClass.Tank:
                    key = TextKeys.ClassTank;
                    break;
                default:
                    return characterClass.ToString();
            }

            Language language = GameServices.Instance != null && GameServices.Instance.LanguageManager != null
                ? GameServices.Instance.LanguageManager.Current
                : null;
            string text = language != null ? language.GetText(key) : null;
            return string.IsNullOrEmpty(text) ? characterClass.ToString() : text;
        }
    }
}
