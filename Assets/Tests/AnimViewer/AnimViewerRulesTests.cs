using System.Collections.Generic;
using System.Linq;
using AnimViewer.Rules;
using NUnit.Framework;

namespace SurvivorJourney.Tests.AnimViewer
{
    public sealed class AnimViewerRulesTests
    {
        private const string Prefix = "prefabs/avatar";

        [Test]
        public void CategoryKeyFor_Subfolder()
        {
            Assert.That(AnimViewerRules.CategoryKeyFor("boss/X.prefab"), Is.EqualTo("boss"));
        }

        [Test]
        public void CategoryKeyFor_Root()
        {
            Assert.That(AnimViewerRules.CategoryKeyFor("X.prefab"), Is.EqualTo(""));
        }

        [Test]
        public void DisplayName_KnownKeys()
        {
            Assert.That(AnimViewerRules.DisplayName("miniboss"), Is.EqualTo("MiniBoss"));
            Assert.That(AnimViewerRules.DisplayName("w3"), Is.EqualTo("W3"));
            Assert.That(AnimViewerRules.DisplayName(""), Is.EqualTo("Khác"));
        }

        [Test]
        public void BuildCategories_OrdersTabsAndSortsPrefabs()
        {
            var paths = new[] { "w2/b.prefab", "boss/Z.prefab", "boss/a.prefab", "hero/h.prefab", "x.prefab" };

            List<CategoryEntry> categories = AnimViewerRules.BuildCategories(paths, Prefix);

            Assert.That(categories.Select(c => c.Name), Is.EqualTo(new[] { "Hero", "Boss", "W2", "Khác" }));
            Assert.That(categories[1].Paths, Is.EqualTo(new[] { "prefabs/avatar/boss/a", "prefabs/avatar/boss/Z" }));
        }

        [Test]
        public void BuildCategories_SkipsEmpty()
        {
            Assert.That(AnimViewerRules.BuildCategories(new string[0], Prefix), Is.Empty);
        }

        [Test]
        public void WrapIndex_Wraps()
        {
            Assert.That(AnimViewerRules.WrapIndex(-1, 5), Is.EqualTo(4));
            Assert.That(AnimViewerRules.WrapIndex(5, 5), Is.EqualTo(0));
        }

        [Test]
        public void WrapIndex_SingleOrEmpty()
        {
            Assert.That(AnimViewerRules.WrapIndex(1, 1), Is.EqualTo(0));
            Assert.That(AnimViewerRules.WrapIndex(3, 0), Is.EqualTo(0));
        }

        [Test]
        public void ClipTime_Loop()
        {
            Assert.That(AnimViewerRules.ClipTime(2.5f, 1f, true), Is.EqualTo(0.5f).Within(1e-5f));
        }

        [Test]
        public void ClipTime_NoLoopClamps()
        {
            Assert.That(AnimViewerRules.ClipTime(2.5f, 1f, false), Is.EqualTo(1f));
        }

        [Test]
        public void ClipTime_ZeroLength()
        {
            Assert.That(AnimViewerRules.ClipTime(3f, 0f, true), Is.EqualTo(0f));
        }

        [Test]
        public void AdvanceTime_LoopKeepsTimeInsideClip()
        {
            // 3 cycles of a 1s clip then +0.25s: must stay at 0.25, not 3.25, so turning Loop off later
            // finishes the current cycle instead of jumping to the last frame.
            Assert.That(AnimViewerRules.AdvanceTime(2.9f, 0.35f, 1f, true), Is.EqualTo(0.25f).Within(1e-4f));
        }

        [Test]
        public void AdvanceTime_NoLoopClampsAtEnd()
        {
            Assert.That(AnimViewerRules.AdvanceTime(0.9f, 0.5f, 1f, false), Is.EqualTo(1f));
        }

        [Test]
        public void AdvanceTime_ZeroLength()
        {
            Assert.That(AnimViewerRules.AdvanceTime(0f, 0.5f, 0f, true), Is.EqualTo(0f));
        }

        [Test]
        public void ClipNames_NullOrEmpty_ReturnsEmpty()
        {
            Assert.That(AnimViewerRules.DistinctClipNames(null), Is.Empty);
        }

        [Test]
        public void DistinctClipNames_RemovesDuplicatesKeepsOrder()
        {
            var names = new[] { "idle", "run", "idle", "", null, "atk" };

            Assert.That(AnimViewerRules.DistinctClipNames(names), Is.EqualTo(new[] { "idle", "run", "atk" }));
        }
    }
}
