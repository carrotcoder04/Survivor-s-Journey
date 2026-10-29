using System;
using System.Collections.Generic;
using System.Linq;

namespace AnimViewer.Rules
{
    public sealed class CategoryEntry
    {
        public string Name;
        public List<string> Paths = new List<string>();
    }

    /// <summary>
    /// Engine-free rules for the Anim Viewer: tab grouping of avatar prefabs, list wrapping and clip timing.
    /// </summary>
    public static class AnimViewerRules
    {
        public const string OtherName = "Khác";

        // Tab order by folder key; unknown keys sort by name after these, "" (root) is always last.
        private static readonly string[] KnownOrder =
            { "hero", "boss", "miniboss", "w1", "w2", "w3", "w4", "w5", "w6", "w7", "w8", "w9", "npc", "ghost" };

        private static readonly Dictionary<string, string> KnownNames = new Dictionary<string, string>
        {
            { "hero", "Hero" }, { "boss", "Boss" }, { "miniboss", "MiniBoss" }, { "npc", "NPC" }, { "ghost", "Ghost" }
        };

        /// <summary>"boss/X.prefab" → "boss"; a prefab directly in the avatar folder → "".</summary>
        public static string CategoryKeyFor(string relativeToAvatar)
        {
            string path = relativeToAvatar.Replace('\\', '/');
            int slash = path.IndexOf('/');
            return slash < 0 ? "" : path.Substring(0, slash).ToLowerInvariant();
        }

        public static string DisplayName(string key)
        {
            if (string.IsNullOrEmpty(key))
                return OtherName;
            if (KnownNames.TryGetValue(key, out string name))
                return name;
            return char.ToUpperInvariant(key[0]) + key.Substring(1);
        }

        /// <summary>Groups prefab paths (relative to the avatar folder, with .prefab) into ordered tabs of Resources paths.</summary>
        public static List<CategoryEntry> BuildCategories(IEnumerable<string> relativePrefabPaths, string resourcesPrefix)
        {
            var byKey = new Dictionary<string, List<string>>();
            foreach (string raw in relativePrefabPaths)
            {
                string path = raw.Replace('\\', '/');
                string key = CategoryKeyFor(path);
                if (!byKey.TryGetValue(key, out List<string> list))
                    byKey[key] = list = new List<string>();

                string noExt = path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
                    ? path.Substring(0, path.Length - ".prefab".Length)
                    : path;
                list.Add(resourcesPrefix.TrimEnd('/') + "/" + noExt);
            }

            return byKey.Keys
                .OrderBy(TabRank)
                .ThenBy(k => k, StringComparer.OrdinalIgnoreCase)
                .Select(k => new CategoryEntry
                {
                    Name = DisplayName(k),
                    Paths = byKey[k].OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList()
                })
                .ToList();
        }

        public static int WrapIndex(int index, int count)
        {
            if (count <= 0)
                return 0;
            int wrapped = index % count;
            return wrapped < 0 ? wrapped + count : wrapped;
        }

        public static float ClipTime(float time, float length, bool loop)
        {
            if (length <= 0f)
                return 0f;
            return loop ? time % length : Math.Min(time, length);
        }

        /// <summary>Playback clock: wraps while looping (so it never runs ahead of the clip), clamps at the end otherwise.</summary>
        public static float AdvanceTime(float time, float delta, float length, bool loop)
        {
            if (length <= 0f)
                return 0f;
            float next = time + delta;
            return loop ? next % length : Math.Min(next, length);
        }

        public static List<string> DistinctClipNames(IEnumerable<string> names)
        {
            if (names == null)
                return new List<string>();
            return names.Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
        }

        private static int TabRank(string key)
        {
            if (key == "")
                return int.MaxValue;
            int known = Array.IndexOf(KnownOrder, key);
            return known >= 0 ? known : KnownOrder.Length;
        }
    }
}
