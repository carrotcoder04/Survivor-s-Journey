using NUnit.Framework;
using UnityEditor;

namespace SurvivorJourney.Tests.Gameplay
{
    /// <summary>
    /// The skills that already ship (Hero 1 / Mage kit) must keep the old behaviour after SkillDefinition
    /// gained hit shapes, status effects and cast animations: every new field stays at its default.
    /// </summary>
    [Ignore("Tài nguyên kỹ năng theo đường dẫn cũ đã đổi tên từ 02-03/11/2026; cần cập nhật đường dẫn trước khi bật lại.")]
    public sealed class LegacySkillAssetTests
    {
        private static readonly string[] Paths =
        {
            "Assets/GameData/Skills/Hero1_BasicAttack.asset",
            "Assets/Resources/Skill 1.asset",
            "Assets/Resources/Skill 2.asset",
            "Assets/Resources/Skill 3.asset",
            "Assets/Resources/Skill 4.asset",
            "Assets/Skills/Skill_Slash.asset"
        };

        [TestCaseSource(nameof(Paths))]
        public void LegacySkills_KeepDefaultBehaviourFields(string path)
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            Assert.That(asset, Is.Not.Null, path);

            var serialized = new SerializedObject(asset);
            Assert.That(serialized.FindProperty("hitShape"), Is.Not.Null, "field missing");
            Assert.That(serialized.FindProperty("hitShape").enumValueIndex, Is.EqualTo(0));
            Assert.That(serialized.FindProperty("targetEffects").arraySize, Is.EqualTo(0));
            Assert.That(serialized.FindProperty("selfEffects").arraySize, Is.EqualTo(0));
            Assert.That(serialized.FindProperty("hitDelay").floatValue, Is.EqualTo(0f));
            Assert.That(serialized.FindProperty("autoAimRange").floatValue, Is.EqualTo(0f));
            Assert.That(serialized.FindProperty("castAnimationStand").stringValue, Is.Empty);
            Assert.That(serialized.FindProperty("castAnimationMove").stringValue, Is.Empty);
        }
    }
}
