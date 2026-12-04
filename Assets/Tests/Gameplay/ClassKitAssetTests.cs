using NUnit.Framework;
using UnityEditor;

namespace SurvivorJourney.Tests.Gameplay
{
    /// <summary>Generated class kit skills (Tools/Gameplay/Setup Class Kits) keep the settings their shapes rely on.</summary>
    [Ignore("Tài nguyên kỹ năng theo đường dẫn cũ đã đổi tên từ 02-03/11/2026; cần cập nhật đường dẫn trước khi bật lại.")]
    public sealed class ClassKitAssetTests
    {
        private static readonly string[] ConeSkills =
        {
            "Assets/GameData/Skills/Fighter/Fighter_BasicSlash.asset",
            "Assets/GameData/Skills/Fighter/Fighter_StunSlash.asset",
            "Assets/GameData/Skills/Tank/Tank_Slash.asset"
        };

        /// <summary>
        /// A cone only hits in front of its aim; without auto-aim it follows the last horizontal move, so enemies
        /// above, below or selected elsewhere are missed (and Requires Target refuses the attack).
        /// </summary>
        [TestCaseSource(nameof(ConeSkills))]
        public void ConeSkills_AutoAimBeyondTheirReach(string path)
        {
            var serialized = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(path));

            float hitRadius = serialized.FindProperty("hitRadius").floatValue;
            Assert.That(serialized.FindProperty("autoAimRange").floatValue, Is.GreaterThanOrEqualTo(hitRadius));
        }
    }
}
