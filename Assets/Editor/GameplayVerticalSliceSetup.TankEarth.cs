using Fusion;
using Gameplay;
using Gameplay.Environment;
using Network.Photon;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tank (Đỡ đòn) earth kit: the networked stone wall summon and a menu that rewrites the Tank's four skill assets from
/// <see cref="TankKit"/> (Setup Class Kits never overwrites existing assets). All numbers are TEMPORARY balancing values.
/// </summary>
public static partial class GameplayVerticalSliceSetup
{
    private const string SummonFolder = "Assets/Prefabs/Summons";
    private const string StoneWallPrefabPath = SummonFolder + "/Summon_StoneWall.prefab";
    // One rock pillar of earth_Wall: thin along the aim, a little longer than the 0.2 spacing so pieces leave no gap.
    private const float StoneWallThickness = 0.16f;
    private const float StoneWallLength = 0.22f;

    /// <summary>Rewrites Tank Skill 1..4 (the basic attack stays) and creates the stone wall prefab when missing.</summary>
    [MenuItem("Tools/Gameplay/Rebuild Tank Kit")]
    public static void RebuildTankKit()
    {
        Report.Clear();
        ClassKit kit = TankKit();
        string folder = $"{ClassSkillRoot}/{kit.Folder}";
        EnsureFolder(folder);
        for (int slot = 1; slot < kit.Skills.Length; slot++)
        {
            string path = $"{folder}/Skill {slot}.asset";
            SkillDefinition skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
            if (skill == null)
            {
                CreateKitSkill(path, kit.Skills[slot], kit);
                Report.Add($"{path}: created ({kit.Skills[slot].Asset}). Run Setup Class Kits to put it on Hero_Tank.");
                continue;
            }

            // Back to defaults first so nothing of the previous skill (dash, pull...) is left behind.
            string assetName = skill.name;
            SkillDefinition defaults = ScriptableObject.CreateInstance<SkillDefinition>();
            EditorUtility.CopySerialized(defaults, skill);
            Object.DestroyImmediate(defaults);
            skill.name = assetName;
            WriteKitSkill(skill, kit.Skills[slot], kit);
            Report.Add($"{path}: {kit.Skills[slot].Asset}");
        }

        AssetDatabase.SaveAssets();
        FinishRun("Tank kit");
    }

    /// <summary>
    /// One networked wall piece the Tank's first skill leaves on the field (several per cast, more per level): Summon
    /// (lifetime, faces the aim) + StoneBarrier (blocks enemies) + the earth_Wall pillar as its visual.
    /// </summary>
    private static NetworkObject EnsureStoneWallPrefab()
    {
        var existing = AssetDatabase.LoadAssetAtPath<NetworkObject>(StoneWallPrefabPath);
        if (existing != null)
        {
            // Each summon is one pillar now: keep the existing prefab (and its references), only fix the barrier size.
            GameObject contents = PrefabUtility.LoadPrefabContents(StoneWallPrefabPath);
            try
            {
                var summon = new SerializedObject(EnsureComponent<Summon>(contents));
                SetProperty(summon, "faceAim", true);
                summon.ApplyModifiedPropertiesWithoutUndo();
                var barrier = new SerializedObject(EnsureComponent<StoneBarrier>(contents));
                SetProperty(barrier, "thickness", StoneWallThickness);
                SetProperty(barrier, "length", StoneWallLength);
                barrier.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(contents, StoneWallPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }

            return AssetDatabase.LoadAssetAtPath<NetworkObject>(StoneWallPrefabPath);
        }

        GameObject wallEffect = AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath("earth_Wall"));
        if (wallEffect == null)
        {
            Report.Add("ERROR earth_Wall effect not found; the stone wall has no visual.");
        }

        EnsureFolder(SummonFolder);
        var root = new GameObject("Summon_StoneWall");
        try
        {
            root.AddComponent<NetworkObject>();
            var wallSummon = new SerializedObject(root.AddComponent<Summon>());
            SetProperty(wallSummon, "faceAim", true);
            wallSummon.ApplyModifiedPropertiesWithoutUndo();
            var barrier = new SerializedObject(root.AddComponent<StoneBarrier>());
            SetProperty(barrier, "thickness", StoneWallThickness);
            SetProperty(barrier, "length", StoneWallLength);
            barrier.ApplyModifiedPropertiesWithoutUndo();
            if (wallEffect != null)
            {
                GameObject visual = Object.Instantiate(wallEffect, root.transform, false);
                visual.name = "Visual";
                // Clone prefabs reference scripts that are not part of this project.
                foreach (Transform child in visual.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.RemoveMonoBehavioursWithMissingScript(child.gameObject);
            }

            PrefabUtility.SaveAsPrefabAsset(root, StoneWallPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }

        AssetDatabase.ImportAsset(StoneWallPrefabPath, ImportAssetOptions.ForceSynchronousImport);
        Report.Add($"Created {StoneWallPrefabPath}.");
        return AssetDatabase.LoadAssetAtPath<NetworkObject>(StoneWallPrefabPath);
    }
}
