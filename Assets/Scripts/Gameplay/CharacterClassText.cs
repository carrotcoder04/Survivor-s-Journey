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
                case CharacterClass.Warrior:
                    key = TextKeys.ClassWarrior;
                    break;
                case CharacterClass.Mage:
                    key = TextKeys.ClassMage;
                    break;
                case CharacterClass.Archer:
                    key = TextKeys.ClassArcher;
                    break;
                case CharacterClass.Assassin:
                    key = TextKeys.ClassAssassin;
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
