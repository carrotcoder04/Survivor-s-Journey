using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fusion;
using Gameplay;
using Gameplay.Data;
using Gameplay.Progression;
using Gameplay.Stats;
using Gameplay.UI;
using Network.Photon;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Idempotent setup for the co-op vertical slice. It reuses existing assets only:
/// - enemy / loot art prefabs under Assets/Clone get NetworkObject + gameplay components in place,
/// - Hero 1 keeps Fire Blow (Skills/Hero1/Skill 1.asset) as Skill 1 and existing VFX prefabs for the rest,
/// - the HUD is wired onto the existing Multiplayer scene and SkillButton prefabs.
/// All numbers it writes are TEMPORARY balancing placeholders (see Documentation/ProjectStatus.md).
/// Run from the menu or batchmode: -executeMethod GameplayVerticalSliceSetup.RunBatch
/// </summary>
public static partial class GameplayVerticalSliceSetup
{
    private const string DataRoot = "Assets/GameData";
    // Each hero keeps its skills in Skills/<Hero>/ named by slot: Skill 0 = basic attack, Skill 1..4.
    private const string Hero1SkillRoot = DataRoot + "/Skills/Hero1";
    private const string AvatarRoot = "Assets/Clone/PhysicsMaterial2D/Resources/prefabs/avatar";
    private const string ItemRoot = "Assets/Clone/PhysicsMaterial2D/Resources/prefabs/item";
    private const string EffectRoot = "Assets/Clone/PhysicsMaterial2D/Resources/prefabs/effects";
    private const string PlayerPrefabPath = "Assets/Prefabs/Players/Player.prefab";
    private const string SkillButtonPrefabPath = "Assets/Prefabs/UI/SkillButton.prefab";
    private const string BasicAttackButtonPrefabPath = "Assets/Prefabs/UI/BasicAttackButton.prefab";
    private const string MultiplayerScenePath = "Assets/Scenes/Multiplayer.unity";
    private const string HeadBarBackgroundSpriteGuid = "4dda2adaa7090fd4a8d9e754795ad450";
    private const string HealthFillSpriteGuid = "002d82b13a395b8449007d0e3da1141a";
    private const string ManaFillSpriteGuid = "ff39e33320a59194c91c2f9dff8c8001";
    private const string PlayerClassPrefabFolder = "Assets/Prefabs/Players";
    private const string PlayerPrefabCatalogPath = "Assets/GameData/Players/PlayerPrefabCatalog.asset";

    private const string BaseHeroPath = "Assets/GameData/Heroes/Hero1.asset";

    // Index = Data.Models.CharacterClass: Mage, Marksman, Fighter, Tank.
    private static readonly (string Name, string AvatarPath, string HeroAsset, string HeroName)[] PlayerClassAvatars =
    {
        ("Player_Mage", $"{AvatarRoot}/hero/Hero1_Return.prefab", "Hero_Mage", "Pháp Sư"),
        ("Player_Marksman", $"{AvatarRoot}/hero/Hero2_Labor.prefab", "Hero_Marksman", "Xạ Thủ"),
        ("Player_Fighter", $"{AvatarRoot}/hero/Hero3_RedGreen.prefab", "Hero_Fighter", "Đấu Sĩ"),
        ("Player_Tank", $"{AvatarRoot}/hero/Hero7.prefab", "Hero_Tank", "Đỡ Đòn")
    };

    private static readonly string[] RosterEnemyKeys = { "BossWorld1", "BossFireSlime", "MiniBossLizard", "MiniBossGiant" };

    private static readonly List<string> Report = new List<string>();

    [MenuItem("Tools/Gameplay/Setup Co-op Vertical Slice")]
    public static void RunFromMenu()
    {
        Run();
        EditorUtility.DisplayDialog("Vertical slice setup", string.Join("\n", Report.Take(40)), "OK");
    }

    public static void RunBatch()
    {
        // When run headless on a ParrelSync clone (the main Editor keeps the project locked), ParrelSync
        // blocks saving prefabs/scenes. This batch run writes on purpose, so the block is lifted for the
        // duration of the run only and the user's preference is restored afterwards.
        const string parrelSyncBlockKey = "ParrelSync_DisableClonesAssetSaving";
        bool hadKey = EditorPrefs.HasKey(parrelSyncBlockKey);
        bool previous = EditorPrefs.GetBool(parrelSyncBlockKey, true);
        EditorPrefs.SetBool(parrelSyncBlockKey, false);
        try
        {
            Run();
        }
        finally
        {
            if (hadKey)
                EditorPrefs.SetBool(parrelSyncBlockKey, previous);
            else
                EditorPrefs.DeleteKey(parrelSyncBlockKey);
        }

        EditorApplication.Exit(Report.Any(line => line.StartsWith("ERROR")) ? 1 : 0);
    }

    /// <summary>
    /// Defend-core mode only: enemies, the 20-wave plan (overwritten), the core and selection HUD in the
    /// Multiplayer scene. Hero, Player.prefab and skill buttons are left untouched.
    /// </summary>
    [MenuItem("Tools/Gameplay/Setup Defend Core Mode")]
    public static void RunDefendCoreFromMenu()
    {
        RunDefendCore();
        EditorUtility.DisplayDialog("Defend core setup", string.Join("\n", Report.Take(40)), "OK");
    }

    public static void RunDefendCore()
    {
        Report.Clear();
        PrepareFolders();
        Dictionary<string, RewardTable> tables = SetupRewardTables();
        Dictionary<string, NetworkObject> loot = SetupLootPrefabs();
        List<EnemyDefinition> enemies = SetupEnemies(tables);
        MatchConfig config = SetupMatchConfig(enemies, tables, loot, forceWavePlan: true);
        SetupMultiplayerScene(config);
        FinishRun("Defend core setup");
    }

    [MenuItem("Tools/Gameplay/Validate Match Config")]
    public static void ValidateMatchConfig()
    {
        MatchConfig config = AssetDatabase.LoadAssetAtPath<MatchConfig>($"{DataRoot}/Match/MatchConfig_CoopRun.asset");
        List<string> problems = new List<string>();
        if (config == null)
            problems.Add("MatchConfig_CoopRun.asset not found. Run Tools/Gameplay/Setup Co-op Vertical Slice.");
        else
            config.Validate(problems);

        Debug.Log(problems.Count == 0 ? "[SETUP] MatchConfig is valid." : "[SETUP] MatchConfig problems:\n" + string.Join("\n", problems));
    }

    /// <summary>
    /// Swaps only the art: one Player.prefab variant per class, and the boss / mini-boss prefabs.
    /// Stat profiles, the wave plan and every other enemy are left untouched.
    /// </summary>
    [MenuItem("Tools/Gameplay/Apply Hero & Boss Roster")]
    public static void ApplyRoster()
    {
        Report.Clear();
        SetupPlayerClassPrefabs();
        foreach (EnemySpec spec in EnemySpecs().Where(spec => RosterEnemyKeys.Contains(spec.Key)))
        {
            CharacterStatProfile profile = AssetDatabase.LoadAssetAtPath<CharacterStatProfile>($"{DataRoot}/Stats/Enemy_{spec.Key}.asset");
            EnemyDefinition definition = AssetDatabase.LoadAssetAtPath<EnemyDefinition>($"{DataRoot}/Enemies/Enemy_{spec.Key}.asset");
            if (profile == null || definition == null)
            {
                Report.Add($"ERROR Enemy_{spec.Key}: stat profile or definition is missing.");
                continue;
            }

            NetworkObject prefab = SetupEnemyPrefab(spec, profile);
            SetObjectFields(definition, new Dictionary<string, object> { ["displayName"] = spec.DisplayName, ["prefab"] = prefab });
            Report.Add($"Enemy_{spec.Key} -> {Path.GetFileNameWithoutExtension(spec.PrefabPath)}");
        }

        FinishRun("Hero & boss roster");
    }

    private static void Run()
    {
        Report.Clear();
        PrepareFolders();
        HeroDefinition hero = SetupHero();
        Dictionary<string, RewardTable> tables = SetupRewardTables();
        Dictionary<string, NetworkObject> loot = SetupLootPrefabs();
        List<EnemyDefinition> enemies = SetupEnemies(tables);
        MatchConfig config = SetupMatchConfig(enemies, tables, loot, forceWavePlan: false);
        SetupPlayerPrefab(hero);
        SetupPlayerClassPrefabs();
        SetupSkillButtonPrefab(SkillButtonPrefabPath, true);
        SetupSkillButtonPrefab(BasicAttackButtonPrefabPath, false);
        SetupMultiplayerScene(config);
        FinishRun("Vertical slice setup");
    }

    private static void PrepareFolders()
    {
        EnsureFolder(DataRoot);
        foreach (string folder in new[] { "Heroes", "Skills", "Enemies", "Rewards", "Match", "Stats" })
            EnsureFolder($"{DataRoot}/{folder}");
    }

    private static void FinishRun(string title)
    {
        AssetDatabase.SaveAssets();
        MatchConfig config = AssetDatabase.LoadAssetAtPath<MatchConfig>($"{DataRoot}/Match/MatchConfig_CoopRun.asset");
        List<string> problems = new List<string>();
        if (config != null && !config.Validate(problems))
            problems.ForEach(problem => Report.Add("ERROR config: " + problem));

        Debug.Log($"[SETUP] {title} finished:\n" + string.Join("\n", Report));
    }

    // ------------------------------------------------------------------ hero & skills

    private static HeroDefinition SetupHero()
    {
        SkillDefinition fireBlow = AssetDatabase.LoadAssetAtPath<SkillDefinition>($"{Hero1SkillRoot}/Skill 1.asset");
        if (fireBlow == null)
            Report.Add("ERROR Hero1/Skill 1.asset (Fire Blow) is missing.");
        else
            SetSkillFields(fireBlow, new Dictionary<string, object> { ["displayName"] = "Fire Blow" });

        // Hero1_Slash.asset already existed (unused); it becomes Skill 2. Its 5s cast was not usable.
        SkillDefinition slash = AssetDatabase.LoadAssetAtPath<SkillDefinition>($"{Hero1SkillRoot}/Hero1_Slash.asset");
        if (slash != null)
        {
            SetSkillFields(slash, new Dictionary<string, object>
            {
                ["displayName"] = "Slash",
                ["castDuration"] = 0.6f,
                ["manaCost"] = 15f,
                ["cooldown"] = 3f,
                ["baseDamage"] = 22f,
                ["hitRadius"] = 0.55f,
                ["targeting"] = (int)SkillTargeting.AllInRadius,
                ["maxTargets"] = 4
            });
        }

        SkillDefinition basic = CreateOrLoadSkill("Skill 0",EffectPath("FireHit_Melee"), new Dictionary<string, object>
        {
            ["displayName"] = "Đánh thường",
            ["playsCastAnimation"] = false,
            ["manaCost"] = 0f,
            ["cooldown"] = 0f,
            ["baseDamage"] = 0f,
            ["castDuration"] = 0.2f,
            ["hitRadius"] = 0.45f,
            ["damageSource"] = (int)SkillDamageSource.AttackPower,
            ["attackPowerMultiplier"] = 1f,
            ["useAttackSpeedAsCooldown"] = true,
            ["requiresTarget"] = true,
            ["damageBonusPerLevel"] = 0f,
            ["cooldownReductionPerLevel"] = 0f
        });
        SkillDefinition flameBurst = CreateOrLoadSkill("Hero1_FlameBurst", EffectPath("BSlime_fireExplo_6x6"), new Dictionary<string, object>
        {
            ["displayName"] = "Flame Burst",
            ["manaCost"] = 30f,
            ["cooldown"] = 6f,
            ["baseDamage"] = 35f,
            ["castDuration"] = 0.8f,
            ["hitRadius"] = 0.9f,
            ["targeting"] = (int)SkillTargeting.AllInRadius,
            ["maxTargets"] = 8,
            ["anchor"] = (int)SkillVisualAnchor.CharacterRoot
        });
        SkillDefinition ultimate = CreateOrLoadSkill("Hero1_Inferno", EffectPath("BSlime_fireExplo_8x8"), new Dictionary<string, object>
        {
            ["displayName"] = "Inferno",
            ["manaCost"] = 60f,
            ["cooldown"] = 18f,
            ["baseDamage"] = 90f,
            ["castDuration"] = 1.2f,
            ["hitRadius"] = 1.4f,
            ["targeting"] = (int)SkillTargeting.AllInRadius,
            ["maxTargets"] = 0,
            ["anchor"] = (int)SkillVisualAnchor.CharacterRoot
        });

        HeroDefinition hero = LoadOrCreate<HeroDefinition>($"{DataRoot}/Heroes/Hero1.asset");
        SerializedObject serialized = new SerializedObject(hero);
        serialized.FindProperty("heroName").stringValue = "Hero 1";
        serialized.FindProperty("basicAttack").objectReferenceValue = basic;
        SerializedProperty skills = serialized.FindProperty("skills");
        skills.arraySize = HeroDefinition.SkillCount;
        skills.GetArrayElementAtIndex(0).objectReferenceValue = fireBlow;
        skills.GetArrayElementAtIndex(1).objectReferenceValue = slash;
        skills.GetArrayElementAtIndex(2).objectReferenceValue = flameBurst;
        skills.GetArrayElementAtIndex(3).objectReferenceValue = ultimate;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(hero);
        Report.Add("Hero1: basic=FireHit_Melee VFX, S1=Fire Blow (Hero1/Skill 1.asset), S2=Hero1_Slash.asset, S3=BSlime_fireExplo_6x6, S4=BSlime_fireExplo_8x8.");
        return hero;
    }

    private static SkillDefinition CreateOrLoadSkill(string assetName, string visualPrefabPath, Dictionary<string, object> fields)
    {
        string path = $"{Hero1SkillRoot}/{assetName}.asset";
        bool existed = File.Exists(path);
        SkillDefinition skill = LoadOrCreate<SkillDefinition>(path);
        GameObject visual = AssetDatabase.LoadAssetAtPath<GameObject>(visualPrefabPath);
        if (visual == null)
            Report.Add($"ERROR VFX prefab not found: {visualPrefabPath}");

        // Only write defaults on creation so designers' later tuning survives a re-run.
        if (!existed)
        {
            fields = new Dictionary<string, object>(fields) { ["visualPrefab"] = visual };
            SetSkillFields(skill, fields);
        }

        return skill;
    }

    private static void SetSkillFields(SkillDefinition skill, Dictionary<string, object> fields)
    {
        SerializedObject serialized = new SerializedObject(skill);
        foreach (KeyValuePair<string, object> field in fields)
            SetProperty(serialized, field.Key, field.Value);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(skill);
    }

    // ------------------------------------------------------------------ rewards

    private static Dictionary<string, RewardTable> SetupRewardTables()
    {
        float[] gray = Tiers(1, 0, 0, 0, 0, 0);
        float[] common = Tiers(1, 1, 0, 0, 0, 0);
        float[] rare = Tiers(0, 0, 1, 1, 0, 0);
        float[] high = Tiers(0, 0, 0, 1, 1, 0);
        float[] top = Tiers(0, 0, 0, 0, 1, 1);

        // Kind weights follow the design reference. Amounts and tier weights are placeholders.
        Dictionary<string, RewardTable> tables = new Dictionary<string, RewardTable>
        {
            ["Normal"] = Table("Reward_Normal",
                new RewardTableEntry(RewardKind.Gold, 70, 1, 3, gray),
                new RewardTableEntry(RewardKind.Fragment, 25, 1, 1, common),
                new RewardTableEntry(RewardKind.RareFragment, 5, 1, 1, rare)),
            ["MiniBoss"] = Table("Reward_MiniBoss",
                new RewardTableEntry(RewardKind.Gold, 40, 8, 15, gray),
                new RewardTableEntry(RewardKind.Fragment, 40, 1, 2, Tiers(1, 1, 1, 0, 0, 0)),
                new RewardTableEntry(RewardKind.RareFragment, 15, 1, 1, rare),
                new RewardTableEntry(RewardKind.Equipment, 5, 1, 1, Tiers(0, 1, 1, 1, 0, 0))),
            ["Boss"] = Table("Reward_Boss",
                new RewardTableEntry(RewardKind.Gold, 25, 20, 40, gray),
                new RewardTableEntry(RewardKind.RareFragment, 40, 1, 2, high),
                new RewardTableEntry(RewardKind.Equipment, 25, 1, 1, Tiers(0, 0, 1, 1, 1, 0)),
                new RewardTableEntry(RewardKind.BossEquipment, 10, 1, 1, top)),
            ["MiniBossChest"] = Table("Reward_MiniBossChest",
                new RewardTableEntry(RewardKind.Gold, 50, 10, 20, gray),
                new RewardTableEntry(RewardKind.Fragment, 30, 2, 3, common),
                new RewardTableEntry(RewardKind.RareFragment, 20, 1, 1, rare)),
            // Guaranteed rare: no gold or common fragments in the final chest.
            ["FinalBossChest"] = Table("Reward_FinalBossChest",
                new RewardTableEntry(RewardKind.RareFragment, 50, 2, 3, top),
                new RewardTableEntry(RewardKind.Equipment, 30, 1, 1, high),
                new RewardTableEntry(RewardKind.BossEquipment, 20, 1, 1, top))
        };
        Report.Add("Reward tables: Normal 70/25/5, MiniBoss 40/40/15/5, Boss 25/40/25/10 + mini-boss chest + final chest (amounts/tiers TEMP).");
        return tables;
    }

    private static RewardTable Table(string name, params RewardTableEntry[] entries)
    {
        RewardTable table = LoadOrCreate<RewardTable>($"{DataRoot}/Rewards/{name}.asset");
        if (table.Entries.Count == 0)
        {
            table.SetEntries(entries);
            EditorUtility.SetDirty(table);
        }

        return table;
    }

    private static float[] Tiers(params float[] weights) => weights;

    // ------------------------------------------------------------------ loot prefabs

    private static Dictionary<string, NetworkObject> SetupLootPrefabs()
    {
        Dictionary<string, NetworkObject> loot = new Dictionary<string, NetworkObject>
        {
            ["Gold"] = MakeNetworked($"{ItemRoot}/Drop_Gold.prefab", root => EnsureComponent<LootDrop>(root)),
            ["Fragment"] = MakeNetworked($"{ItemRoot}/Drop_Elem.prefab", root => EnsureComponent<LootDrop>(root)),
            ["Equipment"] = MakeNetworked($"{ItemRoot}/TreausureBox1.prefab", root => EnsureComponent<LootDrop>(root)),
            ["Chest"] = MakeNetworked($"{ItemRoot}/TreausureBox2.prefab", root => EnsureComponent<LootDrop>(root)),
            ["FinalChest"] = MakeNetworked($"{ItemRoot}/TreausureBox4.prefab", root => EnsureComponent<LootDrop>(root))
        };
        Report.Add("Loot prefabs (reused): Drop_Gold, Drop_Elem, TreausureBox1 (equipment), TreausureBox2 (mini-boss chest), TreausureBox4 (final chest).");
        return loot;
    }

    // ------------------------------------------------------------------ enemies

    private sealed class EnemySpec
    {
        public string Key;
        public string DisplayName;
        public string PrefabPath;
        public EnemyTier Tier;
        public float Health;
        public float Attack;
        public float Defense;
        public float MoveSpeed;
        public int Experience;
        public float DropChance;
        public string DropTable;
        public string ChestTable;
        public float AttackRange;
        public float AttackInterval;
        public float BodyRadius;
    }

    private static EnemySpec[] EnemySpecs()
    {
        // Prefabs chosen from the existing Clone avatar set; all values are TEMP placeholders.
        return new[]
        {
            new EnemySpec { Key = "Slime", DisplayName = "Slime", PrefabPath = $"{AvatarRoot}/w1/Slime_Green.prefab", Tier = EnemyTier.Normal, Health = 30, Attack = 6, Defense = 0, MoveSpeed = 0.55f, Experience = 10, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.12f, AttackInterval = 1.2f, BodyRadius = 0.1f },
            new EnemySpec { Key = "GoblinShield", DisplayName = "Goblin Khiên", PrefabPath = $"{AvatarRoot}/w1/GoblinShields_Blue.prefab", Tier = EnemyTier.Normal, Health = 45, Attack = 8, Defense = 2, MoveSpeed = 0.6f, Experience = 12, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.14f, AttackInterval = 1.2f, BodyRadius = 0.11f },
            new EnemySpec { Key = "SlimeSorcerer", DisplayName = "Slime Pháp Sư", PrefabPath = $"{AvatarRoot}/w1/SlimeSorcerer_Blue.prefab", Tier = EnemyTier.Normal, Health = 55, Attack = 10, Defense = 2, MoveSpeed = 0.62f, Experience = 14, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.18f, AttackInterval = 1.3f, BodyRadius = 0.1f },
            new EnemySpec { Key = "EliteSlime", DisplayName = "Slime Tinh Anh", PrefabPath = $"{AvatarRoot}/w1/Slime_Red.prefab", Tier = EnemyTier.Elite, Health = 120, Attack = 14, Defense = 4, MoveSpeed = 0.7f, Experience = 35, DropChance = 0.6f, DropTable = "Normal", AttackRange = 0.14f, AttackInterval = 1.0f, BodyRadius = 0.12f },
            new EnemySpec { Key = "EliteGoblin", DisplayName = "Goblin Tinh Anh", PrefabPath = $"{AvatarRoot}/w1/GoblinShields_Red.prefab", Tier = EnemyTier.Elite, Health = 150, Attack = 16, Defense = 6, MoveSpeed = 0.68f, Experience = 40, DropChance = 0.6f, DropTable = "Normal", AttackRange = 0.16f, AttackInterval = 1.0f, BodyRadius = 0.12f },
            new EnemySpec { Key = "MiniBossLizard", DisplayName = "Hồ Lô Đồng Tử", PrefabPath = $"{AvatarRoot}/w9/HuluBoy.prefab", Tier = EnemyTier.MiniBoss, Health = 700, Attack = 18, Defense = 6, MoveSpeed = 0.5f, Experience = 150, DropChance = 1f, DropTable = "MiniBoss", ChestTable = "MiniBossChest", AttackRange = 0.22f, AttackInterval = 1.4f, BodyRadius = 0.18f },
            new EnemySpec { Key = "MiniBossGiant", DisplayName = "Titan", PrefabPath = $"{AvatarRoot}/Titan.prefab", Tier = EnemyTier.MiniBoss, Health = 1600, Attack = 26, Defense = 10, MoveSpeed = 0.48f, Experience = 250, DropChance = 1f, DropTable = "MiniBoss", ChestTable = "MiniBossChest", AttackRange = 0.25f, AttackInterval = 1.5f, BodyRadius = 0.2f },
            new EnemySpec { Key = "BossWorld1", DisplayName = "Nữ Hoàng Băng", PrefabPath = $"{AvatarRoot}/boss/IceQueen.prefab", Tier = EnemyTier.Boss, Health = 2200, Attack = 24, Defense = 8, MoveSpeed = 0.45f, Experience = 400, DropChance = 1f, DropTable = "Boss", AttackRange = 0.3f, AttackInterval = 1.6f, BodyRadius = 0.28f },
            new EnemySpec { Key = "BossFireSlime", DisplayName = "Chúa Tể Thế Giới 5", PrefabPath = $"{AvatarRoot}/boss/World5_Boss.prefab", Tier = EnemyTier.Boss, Health = 6000, Attack = 34, Defense = 12, MoveSpeed = 0.45f, Experience = 800, DropChance = 1f, DropTable = "Boss", AttackRange = 0.32f, AttackInterval = 1.5f, BodyRadius = 0.3f },

            // Defend-core mode: one normal type per wave (waves 4-19), stronger each wave. TEMP values.
            new EnemySpec { Key = "FlyingGoblin", DisplayName = "Goblin Bay", PrefabPath = $"{AvatarRoot}/w1/FlyingGoblin_Green.prefab", Tier = EnemyTier.Normal, Health = 65, Attack = 11, Defense = 2, MoveSpeed = 0.65f, Experience = 15, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.16f, AttackInterval = 1.2f, BodyRadius = 0.1f },
            new EnemySpec { Key = "Yeti", DisplayName = "Người Tuyết", PrefabPath = $"{AvatarRoot}/w2/Yeti_Blue.prefab", Tier = EnemyTier.Normal, Health = 85, Attack = 13, Defense = 3, MoveSpeed = 0.6f, Experience = 18, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.16f, AttackInterval = 1.25f, BodyRadius = 0.12f },
            new EnemySpec { Key = "Battery", DisplayName = "Pin Điện", PrefabPath = $"{AvatarRoot}/w2/Battery_Blue.prefab", Tier = EnemyTier.Normal, Health = 95, Attack = 14, Defense = 3, MoveSpeed = 0.62f, Experience = 19, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.16f, AttackInterval = 1.2f, BodyRadius = 0.11f },
            new EnemySpec { Key = "SmallDemon", DisplayName = "Tiểu Quỷ", PrefabPath = $"{AvatarRoot}/w3/SmallDemon_Red.prefab", Tier = EnemyTier.Normal, Health = 105, Attack = 15, Defense = 4, MoveSpeed = 0.7f, Experience = 20, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.15f, AttackInterval = 1.1f, BodyRadius = 0.1f },
            new EnemySpec { Key = "FatDemon", DisplayName = "Quỷ Béo", PrefabPath = $"{AvatarRoot}/w3/FatDemon_Green.prefab", Tier = EnemyTier.Normal, Health = 130, Attack = 17, Defense = 5, MoveSpeed = 0.5f, Experience = 22, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.18f, AttackInterval = 1.4f, BodyRadius = 0.14f },
            new EnemySpec { Key = "Lizard", DisplayName = "Thằn Lằn Đỏ", PrefabPath = $"{AvatarRoot}/w4/Lizard_Red.prefab", Tier = EnemyTier.Normal, Health = 150, Attack = 19, Defense = 5, MoveSpeed = 0.66f, Experience = 25, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.16f, AttackInterval = 1.2f, BodyRadius = 0.12f },
            new EnemySpec { Key = "Stud", DisplayName = "Chiến Binh Thằn Lằn", PrefabPath = $"{AvatarRoot}/w4/Stud_Black.prefab", Tier = EnemyTier.Normal, Health = 165, Attack = 20, Defense = 6, MoveSpeed = 0.64f, Experience = 26, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.17f, AttackInterval = 1.2f, BodyRadius = 0.12f },
            new EnemySpec { Key = "CthulhuThugs", DisplayName = "Tay Sai Cthulhu", PrefabPath = $"{AvatarRoot}/w5/CthulhuThugs_Black.prefab", Tier = EnemyTier.Normal, Health = 185, Attack = 22, Defense = 6, MoveSpeed = 0.62f, Experience = 28, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.17f, AttackInterval = 1.2f, BodyRadius = 0.12f },
            new EnemySpec { Key = "Aliens", DisplayName = "Người Ngoài Hành Tinh", PrefabPath = $"{AvatarRoot}/w6/Aliens_Green.prefab", Tier = EnemyTier.Normal, Health = 200, Attack = 23, Defense = 7, MoveSpeed = 0.66f, Experience = 30, DropChance = 0.3f, DropTable = "Normal", AttackRange = 0.17f, AttackInterval = 1.15f, BodyRadius = 0.12f },
            new EnemySpec { Key = "EliteTreant", DisplayName = "Kiếm Sĩ Cây", PrefabPath = $"{AvatarRoot}/w8/TreantSwordsman_Red.prefab", Tier = EnemyTier.Elite, Health = 550, Attack = 30, Defense = 9, MoveSpeed = 0.68f, Experience = 70, DropChance = 0.6f, DropTable = "Normal", AttackRange = 0.18f, AttackInterval = 1.0f, BodyRadius = 0.13f },
            new EnemySpec { Key = "EliteMonk", DisplayName = "Sát Thủ Thầy Tu", PrefabPath = $"{AvatarRoot}/w5/MonkAssassin_Purple.prefab", Tier = EnemyTier.Elite, Health = 600, Attack = 32, Defense = 9, MoveSpeed = 0.75f, Experience = 75, DropChance = 0.6f, DropTable = "Normal", AttackRange = 0.17f, AttackInterval = 0.95f, BodyRadius = 0.12f },
            new EnemySpec { Key = "EliteDefender", DisplayName = "Vệ Binh Mỏ", PrefabPath = $"{AvatarRoot}/w7/Defender_Red.prefab", Tier = EnemyTier.Elite, Health = 680, Attack = 33, Defense = 12, MoveSpeed = 0.6f, Experience = 80, DropChance = 0.6f, DropTable = "Normal", AttackRange = 0.18f, AttackInterval = 1.1f, BodyRadius = 0.14f },
            new EnemySpec { Key = "EliteZombie", DisplayName = "Xác Sống Lực Sĩ", PrefabPath = $"{AvatarRoot}/w9/ZombieMuscleMan.prefab", Tier = EnemyTier.Elite, Health = 750, Attack = 35, Defense = 11, MoveSpeed = 0.65f, Experience = 85, DropChance = 0.6f, DropTable = "Normal", AttackRange = 0.19f, AttackInterval = 1.05f, BodyRadius = 0.14f }
        };
    }

    private static List<EnemyDefinition> SetupEnemies(Dictionary<string, RewardTable> tables)
    {
        List<EnemyDefinition> definitions = new List<EnemyDefinition>();
        foreach (EnemySpec spec in EnemySpecs())
        {
            CharacterStatProfile profile = LoadOrCreate<CharacterStatProfile>($"{DataRoot}/Stats/Enemy_{spec.Key}.asset");
            WriteStatProfile(profile, spec);

            NetworkObject prefab = SetupEnemyPrefab(spec, profile);

            EnemyDefinition definition = LoadOrCreate<EnemyDefinition>($"{DataRoot}/Enemies/Enemy_{spec.Key}.asset");
            SetObjectFields(definition, new Dictionary<string, object>
            {
                ["displayName"] = spec.DisplayName,
                ["prefab"] = prefab,
                ["tier"] = (int)spec.Tier,
                ["experience"] = spec.Experience,
                ["dropChance"] = spec.DropChance,
                ["dropTable"] = spec.DropTable != null ? tables[spec.DropTable] : null,
                ["chestTable"] = spec.ChestTable != null ? tables[spec.ChestTable] : null,
                ["attackRange"] = spec.AttackRange,
                ["attackInterval"] = spec.AttackInterval,
                ["bodyRadius"] = spec.BodyRadius
            });
            definitions.Add(definition);
        }

        return definitions;
    }

    private static NetworkObject SetupEnemyPrefab(EnemySpec spec, CharacterStatProfile profile)
    {
        NetworkObject prefab = MakeNetworked(spec.PrefabPath, root =>
        {
            Rigidbody2D body = EnsureComponent<Rigidbody2D>(root);
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            CharacterStats stats = EnsureComponent<CharacterStats>(root);
            SetObjectField(stats, "profile", profile);
            CharacterVitals vitals = EnsureComponent<CharacterVitals>(root);
            SetObjectFields(vitals, new Dictionary<string, object>
            {
                ["stats"] = stats,
                ["team"] = (int)CombatTeam.Enemies,
                ["regenerateMana"] = false
            });
            EnsureComponent<EnemyController>(root);
        });
        ReportAnimatorStates(spec.PrefabPath);
        return prefab;
    }

    private static void WriteStatProfile(CharacterStatProfile profile, EnemySpec spec)
    {
        Dictionary<CharacterStatId, float> values = new Dictionary<CharacterStatId, float>
        {
            [CharacterStatId.MaxHealth] = spec.Health,
            [CharacterStatId.MaxMana] = 0f,
            [CharacterStatId.Attack] = spec.Attack,
            [CharacterStatId.Defense] = spec.Defense,
            [CharacterStatId.CritRate] = 0f,
            [CharacterStatId.CritDamage] = 1.5f,
            [CharacterStatId.AttackSpeed] = 1f,
            [CharacterStatId.MoveSpeed] = spec.MoveSpeed,
            [CharacterStatId.CooldownReduction] = 0f,
            [CharacterStatId.SkillDamage] = 1f,
            [CharacterStatId.ManaRegen] = 0f
        };

        SerializedObject serialized = new SerializedObject(profile);
        SerializedProperty entries = serialized.FindProperty("entries");
        entries.arraySize = values.Count;
        int index = 0;
        foreach (KeyValuePair<CharacterStatId, float> value in values)
        {
            SerializedProperty entry = entries.GetArrayElementAtIndex(index++);
            entry.FindPropertyRelative("statId").enumValueIndex = (int)value.Key;
            entry.FindPropertyRelative("baseValue").floatValue = value.Value;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(profile);
    }

    private static void ReportAnimatorStates(string prefabPath)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        Animator animator = prefab != null ? prefab.GetComponentInChildren<Animator>(true) : null;
        AnimatorController controller = animator != null ? animator.runtimeAnimatorController as AnimatorController : null;
        if (controller == null)
        {
            Report.Add($"WARN {Path.GetFileName(prefabPath)} has no AnimatorController.");
            return;
        }

        HashSet<string> states = new HashSet<string>(controller.layers
            .SelectMany(layer => layer.stateMachine.states)
            .Select(state => state.state.name));
        string[] wanted = { "Idle", "Run", "Normal_Attack1_Ready", "Normal_Attack1", "Skill_Attack1", "Death" };
        string found = string.Join(",", wanted.Where(states.Contains));
        string missing = string.Join(",", wanted.Where(name => !states.Contains(name)));
        Report.Add($"{Path.GetFileName(prefabPath)} -> {controller.name}: uses [{found}]" + (missing.Length > 0 ? $" fallback for [{missing}]" : string.Empty));
        if (!states.Contains("Run") || !states.Contains("Normal_Attack1"))
            Report.Add($"WARN {Path.GetFileName(prefabPath)} lacks Run/Normal_Attack1 - consider another prefab.");
    }

    // ------------------------------------------------------------------ match config

    private static MatchConfig SetupMatchConfig(
        List<EnemyDefinition> enemies,
        Dictionary<string, RewardTable> tables,
        Dictionary<string, NetworkObject> loot,
        bool forceWavePlan)
    {
        EnemyDefinition Get(string key) => enemies.First(enemy => enemy.name == $"Enemy_{key}");
        string path = $"{DataRoot}/Match/MatchConfig_CoopRun.asset";
        bool existed = File.Exists(path);
        MatchConfig config = LoadOrCreate<MatchConfig>(path);
        SerializedObject serialized = new SerializedObject(config);

        SerializedProperty catalog = serialized.FindProperty("enemyCatalog");
        catalog.arraySize = enemies.Count;
        for (int index = 0; index < enemies.Count; index++)
            catalog.GetArrayElementAtIndex(index).objectReferenceValue = enemies[index];

        SetProperty(serialized, "goldDropPrefab", loot["Gold"]);
        SetProperty(serialized, "fragmentDropPrefab", loot["Fragment"]);
        SetProperty(serialized, "equipmentDropPrefab", loot["Equipment"]);
        SetProperty(serialized, "chestPrefab", loot["Chest"]);
        SetProperty(serialized, "finalChestPrefab", loot["FinalChest"]);
        SetProperty(serialized, "finalBossChestTable", tables["FinalBossChest"]);

        if (forceWavePlan || !existed || serialized.FindProperty("waves").arraySize != WavePlanRules.WaveCount)
        {
            List<(WaveKind kind, (string key, int count)[] spawns, float health, float damage)> plan = BuildWavePlan();
            SerializedProperty waves = serialized.FindProperty("waves");
            waves.arraySize = plan.Count;
            for (int index = 0; index < plan.Count; index++)
            {
                SerializedProperty wave = waves.GetArrayElementAtIndex(index);
                wave.FindPropertyRelative("kind").enumValueIndex = (int)plan[index].kind;
                wave.FindPropertyRelative("spawnInterval").floatValue = index < 15 ? 0.6f : 0.45f;
                wave.FindPropertyRelative("healthMultiplier").floatValue = plan[index].health;
                wave.FindPropertyRelative("damageMultiplier").floatValue = plan[index].damage;
                wave.FindPropertyRelative("completionExperience").intValue = 20 + 5 * (index + 1);
                SerializedProperty spawns = wave.FindPropertyRelative("spawns");
                spawns.arraySize = plan[index].spawns.Length;
                for (int spawn = 0; spawn < plan[index].spawns.Length; spawn++)
                {
                    SerializedProperty entry = spawns.GetArrayElementAtIndex(spawn);
                    entry.FindPropertyRelative("enemy").objectReferenceValue = Get(plan[index].spawns[spawn].key);
                    entry.FindPropertyRelative("count").intValue = plan[index].spawns[spawn].count;
                }
            }
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(config);
        Report.Add($"MatchConfig: {config.WaveCount} waves (TEMP counts/multipliers), {enemies.Count} enemy types.");
        return config;
    }

    /// <summary>
    /// Defend-core plan: each normal wave is one enemy type (a new type every wave, elites on 16-19);
    /// waves 5/10/15/20 are the mini boss / boss plus six of the previous wave's type. Counts are per gate.
    /// </summary>
    private static List<(WaveKind, (string, int)[], float, float)> BuildWavePlan()
    {
        Dictionary<int, string> normals = new Dictionary<int, string>
        {
            [1] = "Slime", [2] = "GoblinShield", [3] = "SlimeSorcerer", [4] = "FlyingGoblin",
            [6] = "Yeti", [7] = "Battery", [8] = "SmallDemon", [9] = "FatDemon",
            [11] = "Lizard", [12] = "Stud", [13] = "CthulhuThugs", [14] = "Aliens",
            [16] = "EliteTreant", [17] = "EliteMonk", [18] = "EliteDefender", [19] = "EliteZombie"
        };
        Dictionary<int, string> bosses = new Dictionary<int, string>
        {
            [5] = "MiniBossLizard", [10] = "BossWorld1", [15] = "MiniBossGiant", [20] = "BossFireSlime"
        };

        List<(WaveKind, (string, int)[], float, float)> plan = new List<(WaveKind, (string, int)[], float, float)>();
        for (int wave = 1; wave <= WavePlanRules.WaveCount; wave++)
        {
            WaveKind kind = WavePlanRules.GetExpectedKind(wave);
            float health = 1f + (wave - 1) * 0.1f;
            float damage = 1f + (wave - 1) * 0.05f;
            (string, int)[] spawns = bosses.TryGetValue(wave, out string boss)
                ? new[] { (normals[wave - 1], 6), (boss, 1) }
                : new[] { (normals[wave], 4 + wave) };
            plan.Add((kind, spawns, health, damage));
        }

        return plan;
    }

    // ------------------------------------------------------------------ player prefab

    private static void SetupPlayerPrefab(HeroDefinition hero)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            Transform skills = FindDeep(root.transform, "Skills") ?? root.transform;
            Transform statsHost = FindDeep(root.transform, "Stats") ?? root.transform;
            PlayerCombat combat = EnsureComponent<PlayerCombat>(skills.gameObject);
            SetObjectField(combat, "hero", hero);
            EnsureComponent<PlayerProgression>(statsHost.gameObject);

            CharacterVitals vitals = root.GetComponentInChildren<CharacterVitals>(true);
            if (vitals != null)
                SetObjectFields(vitals, new Dictionary<string, object> { ["team"] = (int)CombatTeam.Players, ["regenerateMana"] = true });

            Transform headBar = FindDeep(root.transform, "HeadBar");
            if (headBar != null)
            {
                PlayerHeadBarView view = EnsureComponent<PlayerHeadBarView>(headBar.gameObject);
                SetObjectFields(view, new Dictionary<string, object>
                {
                    ["vitals"] = vitals,
                    ["healthFill"] = FindDeep(headBar, "HpBar")?.Find("Fill")?.GetComponent<Image>(),
                    ["manaFill"] = FindDeep(headBar, "ManaBar")?.Find("Fill")?.GetComponent<Image>(),
                    ["nameText"] = FindDeep(headBar, "Name")?.GetComponent<TMP_Text>(),
                    ["levelText"] = FindDeep(headBar, "LevelText")?.GetComponent<TMP_Text>()
                });
            }
            else
            {
                Report.Add("WARN Player prefab has no HeadBar.");
            }

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Report.Add("Player.prefab: + PlayerCombat (Skills), PlayerProgression (Stats), PlayerHeadBarView (HeadBar).");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>
    /// One Player.prefab variant per class that overrides the Visuals/Sprite art (sprite, controller, offset)
    /// with a hero avatar's, and PlayerCombat's hero with the class's own HeroDefinition. The hero
    /// controllers use the same state names as Player's bindings.
    /// </summary>
    private static void SetupPlayerClassPrefabs()
    {
        GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        PlayerPrefabCatalog catalog = AssetDatabase.LoadAssetAtPath<PlayerPrefabCatalog>(PlayerPrefabCatalogPath);
        if (basePrefab == null || catalog == null)
        {
            Report.Add("ERROR Player.prefab or PlayerPrefabCatalog is missing.");
            return;
        }

        EnsureFolder(PlayerClassPrefabFolder);
        SerializedObject serializedCatalog = new SerializedObject(catalog);
        SerializedProperty classPrefabs = serializedCatalog.FindProperty("classPrefabs");
        classPrefabs.arraySize = PlayerClassAvatars.Length;
        for (int i = 0; i < PlayerClassAvatars.Length; i++)
        {
            (string name, string avatarPath, string heroAsset, string heroName) = PlayerClassAvatars[i];
            HeroDefinition hero = SetupClassHero(heroAsset, heroName);
            GameObject avatar = AssetDatabase.LoadAssetAtPath<GameObject>(avatarPath);
            Animator source = avatar != null
                ? avatar.GetComponentsInChildren<Animator>(true).FirstOrDefault(animator => animator.runtimeAnimatorController != null)
                : null;
            if (source == null)
            {
                Report.Add($"ERROR {avatarPath}: no animated sprite.");
                continue;
            }

            string variantPath = $"{PlayerClassPrefabFolder}/{name}.prefab";
            GameObject variant = SavePlayerVariant(basePrefab, variantPath, source, hero);
            classPrefabs.GetArrayElementAtIndex(i).objectReferenceValue = variant != null ? variant.GetComponent<NetworkObject>() : null;
            Report.Add($"{name} -> {Path.GetFileNameWithoutExtension(avatarPath)}, {heroAsset}");
        }

        serializedCatalog.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(catalog);
    }

    /// <summary>
    /// A class's own HeroDefinition, first copied from Hero1 (same skill assets) so each class can get its
    /// own kit later. An existing asset is never overwritten.
    /// </summary>
    private static HeroDefinition SetupClassHero(string assetName, string heroName)
    {
        string path = $"{DataRoot}/Heroes/{assetName}.asset";
        HeroDefinition hero = AssetDatabase.LoadAssetAtPath<HeroDefinition>(path);
        if (hero != null)
            return hero;

        if (!AssetDatabase.CopyAsset(BaseHeroPath, path))
        {
            Report.Add($"ERROR could not copy {BaseHeroPath} to {path}.");
            return null;
        }

        hero = AssetDatabase.LoadAssetAtPath<HeroDefinition>(path);
        SetObjectField(hero, "heroName", heroName);
        Report.Add($"{assetName}: copied from Hero1.");
        return hero;
    }

    private static GameObject SavePlayerVariant(GameObject basePrefab, string variantPath, Animator source, HeroDefinition hero)
    {
        bool exists = File.Exists(variantPath);
        GameObject root = exists
            ? PrefabUtility.LoadPrefabContents(variantPath)
            : (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
        try
        {
            Transform sprite = FindDeep(root.transform, "Sprite");
            Animator animator = sprite != null ? sprite.GetComponent<Animator>() : null;
            SpriteRenderer renderer = sprite != null ? sprite.GetComponent<SpriteRenderer>() : null;
            if (animator == null || renderer == null)
            {
                Report.Add($"ERROR {PlayerPrefabPath}: Visuals/Sprite needs an Animator and a SpriteRenderer.");
                return null;
            }

            animator.runtimeAnimatorController = source.runtimeAnimatorController;
            SpriteRenderer sourceRenderer = source.GetComponent<SpriteRenderer>();
            if (sourceRenderer != null)
                renderer.sprite = sourceRenderer.sprite;
            sprite.localPosition = source.transform.localPosition;
            sprite.localScale = source.transform.localScale;

            PlayerCombat combat = root.GetComponentInChildren<PlayerCombat>(true);
            if (combat != null && hero != null)
                SetObjectField(combat, "hero", hero);
            else
                Report.Add($"ERROR {variantPath}: PlayerCombat or hero definition is missing.");
            return PrefabUtility.SaveAsPrefabAsset(root, variantPath);
        }
        finally
        {
            if (exists)
                PrefabUtility.UnloadPrefabContents(root);
            else
                Object.DestroyImmediate(root);
        }
    }

    private static void SetupSkillButtonPrefab(string path, bool isSkillButton)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            SkillButtonView view = EnsureComponent<SkillButtonView>(root);
            SetObjectFields(view, new Dictionary<string, object>
            {
                ["combatSlot"] = isSkillButton ? 1 : 0,
                ["button"] = root.GetComponent<Button>(),
                ["icon"] = FindDeep(root.transform, isSkillButton ? "SkillIconPlaceholder" : "AttackIconPlaceholder")?.GetComponent<Image>(),
                ["cooldownText"] = FindDeep(root.transform, "CooldownText")?.GetComponent<Text>(),
                ["label"] = FindDeep(root.transform, isSkillButton ? "MaxLevelPips" : "AttackLabel")?.GetComponent<Text>(),
                ["levelRing"] = FindDeep(root.transform, "SegmentedRing")?.GetComponent<SegmentedRingGraphic>(),
                ["upgradeButton"] = FindDeep(root.transform, "UpgradeButton")?.GetComponent<Button>()
            });

            // The hard-coded "12" cooldown mockup text is replaced at runtime by the real cooldown.
            Text cooldown = FindDeep(root.transform, "CooldownText")?.GetComponent<Text>();
            if (cooldown != null)
                cooldown.text = string.Empty;

            PrefabUtility.SaveAsPrefabAsset(root, path);
            Report.Add($"{Path.GetFileName(path)}: + SkillButtonView.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ------------------------------------------------------------------ Multiplayer scene

    private static void SetupMultiplayerScene(MatchConfig config)
    {
        // Additive, so whatever the user has open (even unsaved) is left alone.
        Scene scene = SceneManager.GetSceneByPath(MultiplayerScenePath);
        bool wasOpen = scene.IsValid() && scene.isLoaded;
        if (!wasOpen)
            scene = EditorSceneManager.OpenScene(MultiplayerScenePath, OpenSceneMode.Additive);
        Scene previousActive = SceneManager.GetActiveScene();
        SceneManager.SetActiveScene(scene); // new GameObjects below must land in this scene
        GameObject[] roots = scene.GetRootGameObjects();

        GameObject directorObject = roots.FirstOrDefault(root => root.GetComponent<MatchDirector>() != null)
            ?? new GameObject("MatchDirector");
        NetworkObject networkObject = EnsureComponent<NetworkObject>(directorObject);
        MatchDirector director = EnsureComponent<MatchDirector>(directorObject);
        SetObjectField(director, "config", config);
        EnsureUniqueSortKey(networkObject, scene);
        SetupDefenseCore(scene);
        SetupTargetSelection(scene);

        GameObject hud = roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true))
            .FirstOrDefault(transform => transform.name == "GameplayHUD")?.gameObject;
        if (hud == null)
        {
            Report.Add("ERROR Multiplayer scene has no GameplayHUD.");
        }
        else
        {
            BuildHud(hud);
            ConfigureSkillButtons(roots);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (previousActive.IsValid() && previousActive != scene)
            SceneManager.SetActiveScene(previousActive);
        if (!wasOpen)
            EditorSceneManager.CloseScene(scene, true);
        Report.Add("Multiplayer.unity: + MatchDirector scene NetworkObject, HUD panels wired to GameplayHudController.");
    }

    private static void EnsureUniqueSortKey(NetworkObject networkObject, Scene scene)
    {
        int maxSortKey = scene.GetRootGameObjects()
            .Select(root => root.GetComponent<NetworkObject>())
            .Where(no => no != null && no != networkObject)
            .Select(no => new SerializedObject(no).FindProperty("SortKey")?.intValue ?? 0)
            .DefaultIfEmpty(0)
            .Max();
        SerializedObject networkObjectData = new SerializedObject(networkObject);
        SerializedProperty sortKey = networkObjectData.FindProperty("SortKey");
        if (sortKey != null && sortKey.intValue <= maxSortKey)
        {
            sortKey.intValue = maxSortKey + 1;
            networkObjectData.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    /// <summary>Placeholder core at the map centre: circle sprite + a copy of the player head bar (HP only).</summary>
    private static void SetupDefenseCore(Scene scene)
    {
        CharacterStatProfile profile = LoadOrCreate<CharacterStatProfile>($"{DataRoot}/Stats/DefenseCore.asset");
        WriteStatProfile(profile, new EnemySpec { Health = 3000, Attack = 0, Defense = 5, MoveSpeed = 0f });

        GameObject core = scene.GetRootGameObjects().FirstOrDefault(root => root.GetComponent<DefenseCore>() != null)
            ?? new GameObject("DefenseCore");
        core.transform.position = Vector3.zero;
        NetworkObject networkObject = EnsureComponent<NetworkObject>(core);
        CharacterStats stats = EnsureComponent<CharacterStats>(core);
        SetObjectField(stats, "profile", profile);
        CharacterVitals vitals = EnsureComponent<CharacterVitals>(core);
        SetObjectFields(vitals, new Dictionary<string, object>
        {
            ["stats"] = stats,
            ["team"] = (int)CombatTeam.Players,
            ["regenerateMana"] = false
        });
        DefenseCore defenseCore = EnsureComponent<DefenseCore>(core);
        SetObjectFields(defenseCore, new Dictionary<string, object> { ["vitals"] = vitals, ["radius"] = 0.35f });
        EnsureUniqueSortKey(networkObject, scene);

        Transform visual = Recreate3D(core.transform, "Visual");
        visual.localScale = Vector3.one * 0.7f;
        SpriteRenderer sprite = visual.gameObject.AddComponent<SpriteRenderer>();
        sprite.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        sprite.color = new Color(0.35f, 0.85f, 1f);

        Transform playerHeadBar = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath)?.transform.Find("HeadBar");
        Transform oldBar = core.transform.Find("HeadBar");
        if (oldBar != null)
            Object.DestroyImmediate(oldBar.gameObject);
        if (playerHeadBar == null)
        {
            Report.Add("WARN core hp bar: Player.prefab has no HeadBar.");
        }
        else
        {
            GameObject bar = Object.Instantiate(playerHeadBar.gameObject, core.transform);
            bar.name = "HeadBar";
            foreach (string unused in new[] { "ManaBar", "Level" })
            {
                Transform child = bar.transform.Find(unused);
                if (child != null)
                    Object.DestroyImmediate(child.gameObject);
            }

            TMP_Text label = bar.transform.Find("Name")?.GetComponent<TMP_Text>();
            if (label != null)
                label.text = "TRỤ";
            SetObjectFields(bar.GetComponent<PlayerHeadBarView>(), new Dictionary<string, object>
            {
                ["vitals"] = vitals,
                ["healthFill"] = bar.transform.Find("HpBar/Fill")?.GetComponent<Image>(),
                ["manaFill"] = null,
                ["nameText"] = null,
                ["levelText"] = null
            });
        }

        Report.Add("Multiplayer.unity: + DefenseCore at (0,0) (HP 3000 / DEF 5 TEMP, placeholder circle).");
    }

    private static void SetupTargetSelection(Scene scene)
    {
        GameObject root = scene.GetRootGameObjects().FirstOrDefault(go => go.GetComponent<TargetSelection>() != null)
            ?? new GameObject("TargetSelection");
        TargetSelection selection = EnsureComponent<TargetSelection>(root);

        Transform marker = Recreate3D(root.transform, "Marker");
        marker.localScale = new Vector3(0.35f, 0.18f, 1f);
        SpriteRenderer ring = marker.gameObject.AddComponent<SpriteRenderer>();
        ring.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        ring.color = new Color(1f, 0.85f, 0.2f, 0.6f);
        ring.sortingOrder = -1;
        ring.enabled = false;
        SetObjectField(selection, "marker", ring);
        Report.Add("Multiplayer.unity: + TargetSelection (tap enemy to select, ring marker).");
    }

    private static Transform Recreate3D(Transform parent, string name)
    {
        Transform existing = parent.Find(name);
        if (existing != null)
            Object.DestroyImmediate(existing.gameObject);

        GameObject created = new GameObject(name);
        created.transform.SetParent(parent, false);
        return created.transform;
    }

    private static void ConfigureSkillButtons(GameObject[] roots)
    {
        List<SkillButtonView> views = roots.SelectMany(root => root.GetComponentsInChildren<SkillButtonView>(true)).ToList();
        List<SkillButtonView> skills = views
            .Where(view => view.name.StartsWith("SkillButton"))
            .OrderBy(view => view.name)
            .ToList();
        for (int index = 0; index < skills.Count; index++)
            SetObjectField(skills[index], "combatSlot", Mathf.Min(index + 1, 4));

        foreach (SkillButtonView basic in views.Where(view => !view.name.StartsWith("SkillButton")))
            SetObjectField(basic, "combatSlot", 0);

        Report.Add($"HUD buttons: {skills.Count} skill buttons -> slots 1..{skills.Count}, basic attack -> slot 0.");
    }

    private static void BuildHud(GameObject hud)
    {
        Font font = AssetDatabase.LoadAssetAtPath<GameObject>(SkillButtonPrefabPath)?
            .GetComponentInChildren<Text>(true)?.font;
        Sprite background = LoadSprite(HeadBarBackgroundSpriteGuid);
        Sprite healthFill = LoadSprite(HealthFillSpriteGuid);
        Sprite manaFill = LoadSprite(ManaFillSpriteGuid);

        GameplayHudController controller = EnsureComponent<GameplayHudController>(hud);
        Transform root = Recreate(hud.transform, "SliceHud");
        Stretch(root as RectTransform);

        // Top bar: wave, phase, team level, EXP.
        RectTransform top = Panel(root, "TopBar", new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(760f, 120f), null);
        Text wave = Label(top, "Wave", font, 40, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(20f, 0f), new Vector2(360f, 50f));
        Text level = Label(top, "TeamLevel", font, 40, TextAnchor.UpperRight, new Vector2(1f, 1f), new Vector2(-20f, 0f), new Vector2(200f, 50f));
        Image expFill = Bar(top, "ExpBar", background, healthFill, new Color(0.35f, 0.85f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -58f), new Vector2(720f, 18f));
        Text exp = Label(top, "ExpText", font, 22, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -52f), new Vector2(720f, 30f));
        Text phase = Label(top, "Phase", font, 28, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -88f), new Vector2(760f, 36f));

        // Local HP/MP.
        RectTransform vitals = Panel(root, "LocalVitals", new Vector2(0f, 0f), new Vector2(40f, 40f), new Vector2(460f, 90f), null);
        Image hp = Bar(vitals, "HpBar", background, healthFill, Color.white, new Vector2(0f, 1f), new Vector2(0f, -10f), new Vector2(440f, 28f));
        Text hpText = Label(vitals, "HpText", font, 22, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(440f, 30f));
        Image mp = Bar(vitals, "MpBar", background, manaFill, Color.white, new Vector2(0f, 1f), new Vector2(0f, -50f), new Vector2(440f, 20f));
        Text mpText = Label(vitals, "MpText", font, 18, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(8f, -46f), new Vector2(440f, 26f));

        // Selected enemy (top right, local only).
        RectTransform boss = Panel(root, "TargetBar", new Vector2(1f, 1f), new Vector2(-20f, -20f), new Vector2(360f, 70f), null);
        Text bossName = Label(boss, "TargetName", font, 26, TextAnchor.MiddleRight, new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(360f, 34f));
        Image bossFill = Bar(boss, "TargetHp", background, healthFill, Color.white, new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(340f, 22f));

        // Result.
        RectTransform result = Panel(root, "ResultPanel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 520f), background, new Color(0f, 0f, 0f, 0.88f));
        Text resultTitle = Label(result, "Title", font, 72, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(860f, 90f));
        Text resultBody = Label(result, "Body", font, 30, TextAnchor.UpperCenter, new Vector2(0.5f, 1f), new Vector2(0f, -140f), new Vector2(860f, 360f));

        SetObjectFields(controller, new Dictionary<string, object>
        {
            ["waveText"] = wave,
            ["phaseText"] = phase,
            ["teamLevelText"] = level,
            ["experienceFill"] = expFill,
            ["experienceText"] = exp,
            ["healthFill"] = hp,
            ["healthText"] = hpText,
            ["manaFill"] = mp,
            ["manaText"] = mpText,
            ["targetRoot"] = boss.gameObject,
            ["targetNameText"] = bossName,
            ["targetHealthFill"] = bossFill,
            ["resultRoot"] = result.gameObject,
            ["resultTitleText"] = resultTitle,
            ["resultBodyText"] = resultBody
        });
        boss.gameObject.SetActive(false);
        result.gameObject.SetActive(false);

        // Mockup panels must not block clicks on the skill buttons.
        foreach (Graphic graphic in new Graphic[] { wave, level, exp, phase, hpText, mpText, bossName })
            graphic.raycastTarget = false;
    }

    // ------------------------------------------------------------------ helpers

    private static NetworkObject MakeNetworked(string prefabPath, System.Action<GameObject> configure)
    {
        if (!File.Exists(prefabPath))
        {
            Report.Add($"ERROR prefab not found: {prefabPath}");
            return null;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            // Clone prefabs reference scripts that are not part of this project; they only spam warnings.
            int removed = 0;
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(child.gameObject);

            EnsureComponent<NetworkObject>(root);
            configure(root);
            // Loot and summons stay put and send their position once; everything else moves.
            if (root.GetComponent<LootDrop>() == null && root.GetComponent<Summon>() == null && !prefabPath.StartsWith(ItemRoot))
                EnsureComponent<NetworkTransform>(root);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            if (removed > 0)
                Report.Add($"{Path.GetFileName(prefabPath)}: removed {removed} missing-script component(s).");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceSynchronousImport);
        GameObject saved = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        NetworkObject networkObject = saved != null ? saved.GetComponent<NetworkObject>() : null;
        if (networkObject == null)
            Report.Add($"ERROR {Path.GetFileName(prefabPath)} has no NetworkObject after save.");
        return networkObject;
    }

    private static T EnsureComponent<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component != null ? component : target.AddComponent<T>();
    }

    // Effect prefabs are grouped into subfolders under EffectRoot, so look them up by file name.
    private static string EffectPath(string prefabName)
    {
        foreach (string guid in AssetDatabase.FindAssets($"{prefabName} t:Prefab", new[] { EffectRoot }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == prefabName)
                return path;
        }
        return $"{EffectRoot}/{prefabName}.prefab";
    }

    private static T LoadOrCreate<T>(string path) where T : ScriptableObject
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null)
            return asset;

        asset = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    private static void SetObjectField(Object target, string field, object value)
    {
        SetObjectFields(target, new Dictionary<string, object> { [field] = value });
    }

    private static void SetObjectFields(Object target, Dictionary<string, object> fields)
    {
        SerializedObject serialized = new SerializedObject(target);
        foreach (KeyValuePair<string, object> field in fields)
            SetProperty(serialized, field.Key, field.Value);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(target);
    }

    private static void SetProperty(SerializedObject serialized, string name, object value)
    {
        SerializedProperty property = serialized.FindProperty(name);
        if (property == null)
        {
            Report.Add($"WARN {serialized.targetObject.GetType().Name} has no serialized field '{name}'.");
            return;
        }

        switch (property.propertyType)
        {
            case SerializedPropertyType.ObjectReference:
                property.objectReferenceValue = value as Object;
                break;
            case SerializedPropertyType.Boolean:
                property.boolValue = (bool)value;
                break;
            case SerializedPropertyType.Float:
                property.floatValue = System.Convert.ToSingle(value);
                break;
            case SerializedPropertyType.Integer:
                property.intValue = System.Convert.ToInt32(value);
                break;
            case SerializedPropertyType.Enum:
                property.enumValueIndex = System.Convert.ToInt32(value);
                break;
            case SerializedPropertyType.String:
                property.stringValue = (string)value;
                break;
            case SerializedPropertyType.Vector3:
                property.vector3Value = (Vector3)value;
                break;
            case SerializedPropertyType.LayerMask:
                property.intValue = System.Convert.ToInt32(value);
                break;
            default:
                Report.Add($"WARN unsupported property type for '{name}'.");
                break;
        }
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root == null)
            return null;

        return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(transform => transform.name == name);
    }

    private static Sprite LoadSprite(string guid)
    {
        string path = AssetDatabase.GUIDToAssetPath(guid);
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static Transform Recreate(Transform parent, string name)
    {
        Transform existing = parent.Find(name);
        if (existing != null)
            Object.DestroyImmediate(existing.gameObject);

        GameObject created = new GameObject(name, typeof(RectTransform));
        created.layer = parent.gameObject.layer;
        created.transform.SetParent(parent, false);
        created.transform.SetAsFirstSibling();
        return created.transform;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static RectTransform Panel(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size, Sprite sprite, Color? color = null)
    {
        GameObject panel = new GameObject(name, typeof(RectTransform));
        panel.layer = parent.gameObject.layer;
        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        if (sprite != null)
        {
            Image image = panel.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color ?? Color.white;
        }

        return rect;
    }

    private static Text Label(Transform parent, string name, Font font, int size, TextAnchor alignment, Vector2 anchor, Vector2 position, Vector2 box)
    {
        RectTransform rect = Panel(parent, name, anchor, position, box, null);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        Outline outline = rect.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        return text;
    }

    private static Image Bar(Transform parent, string name, Sprite background, Sprite fill, Color fillColor, Vector2 anchor, Vector2 position, Vector2 size)
    {
        RectTransform frame = Panel(parent, name, anchor, position, size, background, new Color(0f, 0f, 0f, 0.6f));
        RectTransform fillRect = Panel(frame, "Fill", new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(4f, 4f), fill, fillColor);
        Image image = fillRect.GetComponent<Image>();
        image.type = Image.Type.Filled;
        image.fillMethod = Image.FillMethod.Horizontal;
        image.fillOrigin = (int)Image.OriginHorizontal.Left;
        image.fillAmount = 1f;
        image.raycastTarget = false;
        frame.GetComponent<Image>().raycastTarget = false;
        return image;
    }
}
