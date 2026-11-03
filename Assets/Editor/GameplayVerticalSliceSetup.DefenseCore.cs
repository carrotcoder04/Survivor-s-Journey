using Network.Photon;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Defense core look and combat wiring: the OpticalPrism crystal tower as its visual (its Animator plays the attack),
/// a water bullet as its shot and a water push as its defense pulse. Numbers live on the DefenseCore component.
/// </summary>
public static partial class GameplayVerticalSliceSetup
{
    private const string CoreVisualPrefabPath = "Assets/Clone/PhysicsMaterial2D/Resources/prefabs/avatar/w2/OpticalPrism_Blue.prefab";
    private const float CoreVisualScale = 1.4f;

    /// <summary>Re-skins the core in the Multiplayer scene without running the whole Defend Core setup.</summary>
    [MenuItem("Tools/Gameplay/Upgrade Defense Core")]
    public static void UpgradeDefenseCore()
    {
        Report.Clear();
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Scene scene = EditorSceneManager.OpenScene(MultiplayerScenePath, OpenSceneMode.Single);
        DefenseCore core = Object.FindFirstObjectByType<DefenseCore>(FindObjectsInactive.Include);
        if (core == null)
        {
            Report.Add("ERROR no DefenseCore in the Multiplayer scene; run Tools/Gameplay/Setup Defend Core Mode first.");
            FinishRun("Defense core");
            return;
        }

        BuildDefenseCoreVisual(core);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        FinishRun("Defense core");
    }

    /// <summary>Replaces the core's "Visual" child with the crystal tower and wires the shot and pulse visuals.</summary>
    private static void BuildDefenseCoreVisual(DefenseCore core)
    {
        Transform visual = Recreate3D(core.transform, "Visual");
        Animator animator = null;
        Transform muzzle = null;
        GameObject tower = AssetDatabase.LoadAssetAtPath<GameObject>(CoreVisualPrefabPath);
        if (tower == null)
        {
            Report.Add($"ERROR {CoreVisualPrefabPath} not found; the core has no visual.");
        }
        else
        {
            GameObject instance = Object.Instantiate(tower, visual, false);
            instance.name = tower.name;
            instance.transform.localScale = Vector3.one * CoreVisualScale;
            foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(child.gameObject);
            // It is an enemy avatar: drop its colliders so it neither blocks movement nor gets targeted as an enemy.
            foreach (Collider2D collider in instance.GetComponentsInChildren<Collider2D>(true))
                Object.DestroyImmediate(collider);
            animator = instance.GetComponentInChildren<Animator>(true);
            muzzle = FindDeep(instance.transform, "AttackPos");
        }

        SetObjectFields(core, new System.Collections.Generic.Dictionary<string, object>
        {
            ["animator"] = animator,
            ["muzzle"] = muzzle,
            ["shotPrefab"] = AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath("Mage_WaterBullet")),
            ["pulseEffect"] = AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath("Passive_WaterPush_6x6"))
        });
        Report.Add($"{core.name}: crystal tower visual, shot Mage_WaterBullet, pulse Passive_WaterPush_6x6.");
    }
}
