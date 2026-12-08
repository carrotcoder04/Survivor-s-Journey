using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Head icon and portrait art of each class from the Clone Resources (texture/bigicon), matching the skin each class
    /// prefab wears. Index = Data.Models.CharacterClass: Mage, Marksman, Fighter, Tank.
    /// </summary>
    public static class CharacterIcons
    {
        private const string Folder = "texture/bigicon/";
        private static readonly string[] Skins = { "Return_1", "Labor_2", "RedGreen_3", "7" };

        /// <summary>Square head icon (128x128), or null for an unknown class.</summary>
        public static Sprite Head(int characterClass) => Load("Icon_MPHead_", characterClass);

        /// <summary>Tall half-body portrait (about 300x370), or null for an unknown class.</summary>
        public static Sprite Portrait(int characterClass) => Load("UI_RIHead_", characterClass);

        private static Sprite Load(string prefix, int characterClass)
        {
            return characterClass >= 0 && characterClass < Skins.Length
                ? UnityEngine.Resources.Load<Sprite>(Folder + prefix + Skins[characterClass])
                : null;
        }
    }
}
