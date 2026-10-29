using System.Collections.Generic;
using System.Linq;
using AnimViewer.Rules;
using UnityEditor;
using UnityEngine;

namespace AnimViewer.EditorTools
{
    public static class AnimViewerCatalogBuilder
    {
        public const string CatalogPath = "Assets/AnimViewer/AnimViewerCatalog.asset";
        private const string AvatarRoot = "Assets/Clone/PhysicsMaterial2D/Resources/prefabs/avatar";
        private const string ResourcesPrefix = "prefabs/avatar";

        [MenuItem("Tools/Anim Viewer/Rebuild Catalog")]
        private static void RebuildMenu() => Rebuild();

        public static AnimViewerCatalog Rebuild()
        {
            var relativePaths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { AvatarRoot }))
            {
                string relative = AssetDatabase.GUIDToAssetPath(guid).Substring(AvatarRoot.Length + 1);
                // Only prefabs directly in avatar/ or one folder deep: a tab per folder.
                if (relative.Count(c => c == '/') <= 1)
                    relativePaths.Add(relative);
            }

            List<AnimViewerCatalog.Category> categories = AnimViewerRules.BuildCategories(relativePaths, ResourcesPrefix)
                .Select(c => new AnimViewerCatalog.Category { name = c.Name, resourcePaths = c.Paths.ToArray() })
                .ToList();

            var catalog = AssetDatabase.LoadAssetAtPath<AnimViewerCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<AnimViewerCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            catalog.SetCategories(categories);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();

            Debug.Log($"[AnimViewer] Catalog: {categories.Count} tab, {categories.Sum(c => c.resourcePaths.Length)} prefab " +
                      $"({string.Join(", ", categories.Select(c => $"{c.name} {c.resourcePaths.Length}"))})", catalog);
            return catalog;
        }
    }
}
