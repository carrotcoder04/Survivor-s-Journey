using System.Collections.Generic;
using System.Linq;
using Gameplay;
using Gameplay.Combat;
using Gameplay.Data;
using Gameplay.Stats;
using Network.Photon;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Class kits for Marksman, Fighter and Tank: skill assets, hero slots, class stat multipliers, the status
/// effect VFX catalog and the CharacterStatus components on Player.prefab and the enemy prefabs.
/// Idempotent: existing assets and hand-tuned values are never overwritten. Hero1 / Hero_Mage are untouched.
/// All numbers are TEMPORARY balancing placeholders.
/// </summary>
public static partial class GameplayVerticalSliceSetup
{
    private const string ClassSkillRoot = "Assets/GameData/Skills";
    private const string StatusCatalogPath = "Assets/GameData/Status/StatusEffectVisualCatalog.asset";
    private const string LineAimTemplatePath = "Assets/Resources/Skill 2.asset";
    private const string GroundAimTemplatePath = "Assets/Resources/Skill 4.asset";

    /// <summary>
    /// Seconds from the cast to the frame of the shoot clip (HeroShootAttackStand, 8 frames at 12 fps) where the hand lets go of the
    /// bow. Shared by the basic attack and all four skills as Hit Delay: the hit, the shot and the VFX wait this long.
    /// Change it, then run Tools/Gameplay/Apply Marksman Release Delay to push it to the existing assets.
    /// </summary>
    private const float MarksmanReleaseDelay = 0.5f;

    /// <summary>Length of the shoot clip, so the pose plays through the release and the recoil.</summary>
    private const float MarksmanCastDuration = 0.67f;

    private static readonly string[] MarksmanSkillAssets =
    {
        "Marksman_FireArrow", "Marksman_FrostSnipe", "Marksman_FrostTrap", "Marksman_ElecFall", "Marksman_FireSnipe"
    };

    private enum KitAim
    {
        None,
        Line,
        Ground
    }

    private sealed class KitSkill
    {
        public string Asset;
        public string Vfx;
        public bool Basic;
        public KitAim Aim;
        public Dictionary<string, object> Fields = new Dictionary<string, object>();
        public StatusEffectSpec[] Target = new StatusEffectSpec[0];
        public StatusEffectSpec[] Self = new StatusEffectSpec[0];
    }

    private sealed class ClassKit
    {
        public string Folder;
        public string Hero;
        public string AnimStand;
        public string AnimMove;
        /// <summary>Basic attack, then skills 1..4.</summary>
        public KitSkill[] Skills;
        public ClassStatModifier[] Stats;
    }

    [MenuItem("Tools/Gameplay/Setup Class Kits")]
    public static void SetupClassKits()
    {
        Report.Clear();
        EnsureFolder(ClassSkillRoot);
        HeroDefinition baseHero = AssetDatabase.LoadAssetAtPath<HeroDefinition>(BaseHeroPath);
        foreach (ClassKit kit in ClassKits())
            SetupClassKit(kit, baseHero);

        StatusEffectVisualCatalog catalog = SetupStatusCatalog();
        AddStatusComponents(PlayerPrefabPath, catalog);
        foreach (EnemySpec spec in EnemySpecs())
            AddStatusComponents(spec.PrefabPath, catalog);

        FinishRun("Class kits");
    }

    /// <summary>Pushes MarksmanReleaseDelay / MarksmanCastDuration to the existing Marksman skill assets.</summary>
    [MenuItem("Tools/Gameplay/Apply Marksman Release Delay")]
    public static void ApplyMarksmanReleaseDelay()
    {
        Report.Clear();
        foreach (string asset in MarksmanSkillAssets)
        {
            string path = $"{ClassSkillRoot}/Marksman/{asset}.asset";
            SkillDefinition skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
            if (skill == null)
            {
                Report.Add($"ERROR {path} is missing.");
                continue;
            }

            SerializedObject serialized = new SerializedObject(skill);
            SetProperty(serialized, "hitDelay", MarksmanReleaseDelay);
            SetProperty(serialized, "castDuration", MarksmanCastDuration);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(skill);
        }

        AssetDatabase.SaveAssets();
        FinishRun("Marksman release delay");
    }

    private static IEnumerable<ClassKit> ClassKits()
    {
        yield return new ClassKit
        {
            Folder = "Marksman",
            Hero = "Hero_Marksman",
            AnimStand = "HeroShootAttackStand",
            AnimMove = "HeroShootAttackMove",
            Stats = new[] { new ClassStatModifier(CharacterStatId.AttackSpeed, 1.3f), new ClassStatModifier(CharacterStatId.MaxHealth, 0.85f) },
            Skills = new[]
            {
                Basic("Marksman_FireArrow", "Hunt_FireArrow", Fields(
                    ("projectileSpeed", 5f), ("projectileRange", 2.5f), ("maxTargets", 1), ("autoAimRange", 2f), ("hitRadius", 0.15f),
                    ("hitDelay", MarksmanReleaseDelay), ("castDuration", MarksmanCastDuration), ("warningPrefab", null))),
                Skill("Marksman_FrostSnipe", "Hunt_FrostSnipe", 1, KitAim.Line, Fields(
                    ("hitShape", (int)SkillHitShape.Line), ("lineLength", 2.5f), ("lineWidth", 0.3f),
                    ("hitDelay", MarksmanReleaseDelay), ("castDuration", MarksmanCastDuration), ("warningPrefab", null)),
                    target: Effects((StatusEffectType.Slow, 0.4f, 2f))),
                // Frost totem: stands for 5s and, every 0.6s, the server shoots the closest enemy within 1.8 units.
                Skill("Marksman_FrostTrap", "Hunt_FrostTrap", 2, KitAim.Ground, Fields(
                    ("hitShape", (int)SkillHitShape.Turret), ("targetRange", 1f), ("hitRadius", 0.35f), ("zoneDuration", 5f),
                    ("zoneTickInterval", 0.6f), ("baseDamage", 8f), ("maxTargets", 1), ("turretRange", 1.8f), ("turretShotSpeed", 5f),
                    ("turretShotRange", 2.2f), ("turretShotHitRadius", 0.12f), ("turretShotVfx", "Hunt_FrostArrow"),
                    ("hitDelay", MarksmanReleaseDelay), ("castDuration", MarksmanCastDuration), ("warningPrefab", null)),
                    target: Effects((StatusEffectType.Slow, 0.5f, 1f))),
                Skill("Marksman_ElecFall", "Hunt_ElecFall", 3, KitAim.Ground, Fields(
                    ("hitShape", (int)SkillHitShape.Zone), ("targetRange", 1f), ("hitRadius", 0.45f), ("zoneDuration", 3f),
                    ("zoneTickInterval", 0.3f), ("baseDamage", 12f),
                    ("hitDelay", MarksmanReleaseDelay), ("castDuration", MarksmanCastDuration), ("warningPrefab", null))),
                Skill("Marksman_FireSnipe", "Hunt_FireSnipe", 4, KitAim.Line, Fields(
                    ("hitShape", (int)SkillHitShape.Line), ("lineLength", 3.5f), ("lineWidth", 0.35f),
                    ("hitDelay", MarksmanReleaseDelay), ("castDuration", MarksmanCastDuration)),
                    target: Effects((StatusEffectType.Knockback, 0.3f, 0f)))
            }
        };

        yield return new ClassKit
        {
            Folder = "Fighter",
            Hero = "Hero_Fighter",
            AnimStand = "Skill_Attack1",
            AnimMove = "Skill_Attack1",
            Stats = new[] { new ClassStatModifier(CharacterStatId.MaxHealth, 1.2f), new ClassStatModifier(CharacterStatId.Attack, 1.2f) },
            Skills = new[]
            {
                Basic("Fighter_BasicSlash", "Samuri_BasicSlash", Fields(
                    ("hitShape", (int)SkillHitShape.Cone), ("coneAngle", 120f), ("hitRadius", 0.4f), ("autoAimRange", 0.6f))),
                Skill("Fighter_DashSlash", "Samuri_DashSlash", 1, KitAim.Line, Fields(
                    ("hitShape", (int)SkillHitShape.Dash), ("dashDistance", 0.8f), ("dashDuration", 0.2f), ("hitRadius", 0.25f),
                    ("anchor", (int)SkillVisualAnchor.CharacterRoot))),
                Skill("Fighter_RingSlash", "Samuri_RingSlash_4x4", 2, KitAim.None, AroundSelf(0.5f)),
                Skill("Fighter_StunSlash", "Samuri_StunSlash", 3, KitAim.None, Fields(
                    ("hitShape", (int)SkillHitShape.Cone), ("coneAngle", 100f), ("hitRadius", 0.5f), ("autoAimRange", 0.7f)),
                    target: Effects((StatusEffectType.Stun, 1f, 1f))),
                Skill("Fighter_MutiSlash", "Samuri_MutiSlash", 4, KitAim.None, Fields(
                    ("chainCount", 6), ("chainSpacing", 0f), ("chainInterval", 0.15f), ("chainStartRadius", 0f), ("hitRadius", 0.5f),
                    ("baseDamage", 20f)))
            }
        };

        yield return new ClassKit
        {
            Folder = "Tank",
            Hero = "Hero_Tank",
            Stats = new[]
            {
                new ClassStatModifier(CharacterStatId.MaxHealth, 1.6f),
                new ClassStatModifier(CharacterStatId.Defense, 1.5f),
                new ClassStatModifier(CharacterStatId.MoveSpeed, 0.9f)
            },
            Skills = new[]
            {
                Basic("Tank_Slash", "Swdm_slash", Fields(
                    ("hitShape", (int)SkillHitShape.Cone), ("coneAngle", 110f), ("hitRadius", 0.38f), ("attackPowerMultiplier", 0.8f),
                    ("autoAimRange", 0.58f))),
                Skill("Tank_Charge", "Swdm_charge", 1, KitAim.Line, Fields(
                    ("hitShape", (int)SkillHitShape.Dash), ("dashDistance", 1f), ("dashDuration", 0.25f), ("hitRadius", 0.25f),
                    ("anchor", (int)SkillVisualAnchor.CharacterRoot)),
                    target: Effects((StatusEffectType.Stun, 1f, 0.8f))),
                Skill("Tank_ShieldStart", "Swdm_ShieldStart", 2, KitAim.None, Fields(
                    ("hitShape", (int)SkillHitShape.Self), ("baseDamage", 0f), ("anchor", (int)SkillVisualAnchor.CharacterRoot)),
                    self: Effects((StatusEffectType.Shield, 0.25f, 4f), (StatusEffectType.DamageReduction, 0.3f, 4f))),
                Skill("Tank_Push", "Kit_Push", 3, KitAim.None, AroundSelf(0.5f),
                    target: Effects((StatusEffectType.Taunt, 0f, 3f), (StatusEffectType.Knockback, 0.3f, 0f))),
                Skill("Tank_Gravity", "Kit_Gravity", 4, KitAim.Ground, Fields(
                    ("hitShape", (int)SkillHitShape.Zone), ("zoneDuration", 0.01f), ("zoneTickInterval", 0.05f), ("targetRange", 1f),
                    ("hitRadius", 0.6f), ("hitDelay", 0.5f)),
                    target: Effects((StatusEffectType.Pull, 0.5f, 0f), (StatusEffectType.Taunt, 0f, 3f)))
            }
        };
    }

    /// <summary>One hit around the caster's pivot (a Zone that lasts a single tick).</summary>
    private static Dictionary<string, object> AroundSelf(float radius)
    {
        return Fields(
            ("hitShape", (int)SkillHitShape.Zone), ("zoneDuration", 0.01f), ("zoneTickInterval", 0.05f), ("hitRadius", radius),
            ("anchor", (int)SkillVisualAnchor.CharacterRoot));
    }

    private static KitSkill Basic(string asset, string vfx, Dictionary<string, object> fields)
    {
        var skill = new KitSkill { Asset = asset, Vfx = vfx, Basic = true, Fields = fields };
        skill.Fields["useAttackSpeedAsCooldown"] = true;
        skill.Fields["damageSource"] = (int)SkillDamageSource.AttackPower;
        skill.Fields["manaCost"] = 0f;
        skill.Fields["playsCastAnimation"] = false;
        skill.Fields["requiresTarget"] = true;
        if (!skill.Fields.ContainsKey("castDuration"))
            skill.Fields["castDuration"] = 0.4f;
        return skill;
    }

    /// <param name="slot">1..4; sets the placeholder mana / cooldown / damage of that slot.</param>
    private static KitSkill Skill(
        string asset,
        string vfx,
        int slot,
        KitAim aim,
        Dictionary<string, object> fields,
        StatusEffectSpec[] target = null,
        StatusEffectSpec[] self = null)
    {
        float[] mana = { 20f, 25f, 30f, 50f };
        float[] cooldown = { 4f, 7f, 9f, 20f };
        float[] damage = { 30f, 35f, 40f, 90f };
        var skill = new KitSkill
        {
            Asset = asset,
            Vfx = vfx,
            Aim = aim,
            Fields = new Dictionary<string, object>
            {
                ["manaCost"] = mana[slot - 1],
                ["cooldown"] = cooldown[slot - 1],
                ["baseDamage"] = damage[slot - 1],
                ["castDuration"] = 0.5f,
                ["playsCastAnimation"] = true
            },
            Target = target ?? new StatusEffectSpec[0],
            Self = self ?? new StatusEffectSpec[0]
        };

        // Kit-specific values win over the slot placeholders.
        foreach (KeyValuePair<string, object> field in fields)
            skill.Fields[field.Key] = field.Value;
        return skill;
    }

    private static Dictionary<string, object> Fields(params (string Name, object Value)[] fields)
    {
        return fields.ToDictionary(field => field.Name, field => field.Value);
    }

    private static StatusEffectSpec[] Effects(params (StatusEffectType Type, float Magnitude, float Duration)[] effects)
    {
        return effects.Select(effect => new StatusEffectSpec(effect.Type, effect.Magnitude, effect.Duration)).ToArray();
    }

    private static void SetupClassKit(ClassKit kit, HeroDefinition baseHero)
    {
        string folder = $"{ClassSkillRoot}/{kit.Folder}";
        EnsureFolder(folder);
        HeroDefinition hero = AssetDatabase.LoadAssetAtPath<HeroDefinition>($"{DataRoot}/Heroes/{kit.Hero}.asset");
        if (hero == null)
        {
            Report.Add($"ERROR {kit.Hero}.asset is missing; run Tools/Gameplay/Apply Hero & Boss Roster first.");
            return;
        }

        SerializedObject serializedHero = new SerializedObject(hero);
        for (int slot = 0; slot < kit.Skills.Length; slot++)
        {
            SkillDefinition skill = CreateKitSkill($"{folder}/{kit.Skills[slot].Asset}.asset", kit.Skills[slot], kit);
            SerializedProperty property = slot == 0
                ? serializedHero.FindProperty("basicAttack")
                : serializedHero.FindProperty("skills").GetArrayElementAtIndex(slot - 1);
            Object current = property.objectReferenceValue;
            // Only replace a slot that still holds Hero1's skill (or nothing): a hand-picked skill stays.
            if (current == null || (baseHero != null && current == baseHero.GetSkillForSlot(slot)))
                property.objectReferenceValue = skill;
        }

        SerializedProperty stats = serializedHero.FindProperty("classStatModifiers");
        if (stats.arraySize == 0)
        {
            stats.arraySize = kit.Stats.Length;
            for (int index = 0; index < kit.Stats.Length; index++)
            {
                SerializedProperty entry = stats.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("stat").enumValueIndex = (int)kit.Stats[index].stat;
                entry.FindPropertyRelative("multiplier").floatValue = kit.Stats[index].multiplier;
            }
        }

        serializedHero.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(hero);
        Report.Add($"{kit.Hero}: {string.Join(", ", kit.Skills.Select(skill => skill.Asset))}");
    }

    /// <summary>Creates the skill once; an existing asset (possibly hand-tuned) is returned as it is.</summary>
    private static SkillDefinition CreateKitSkill(string path, KitSkill spec, ClassKit kit)
    {
        SkillDefinition existing = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
        if (existing != null)
            return existing;

        SkillDefinition skill = ScriptableObject.CreateInstance<SkillDefinition>();
        AssetDatabase.CreateAsset(skill, path);

        GameObject vfx = AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath(spec.Vfx));
        if (vfx == null)
            Report.Add($"ERROR {spec.Asset}: VFX {spec.Vfx} not found.");

        var fields = new Dictionary<string, object>(spec.Fields) { ["displayName"] = spec.Asset, ["visualPrefab"] = vfx };
        if (!string.IsNullOrEmpty(kit.AnimStand))
        {
            fields["castAnimationStand"] = kit.AnimStand;
            fields["castAnimationMove"] = kit.AnimMove ?? string.Empty;
        }

        if (fields.TryGetValue("turretShotVfx", out object shotVfx))
        {
            fields.Remove("turretShotVfx");
            fields["turretShotPrefab"] = AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath((string)shotVfx));
        }

        // A kit that lists "warningPrefab" (even as null) decides it itself; otherwise a Hit Delay gets the range marker.
        if (!fields.ContainsKey("warningPrefab") && fields.TryGetValue("hitDelay", out object delay) && System.Convert.ToSingle(delay) > 0f)
            fields["warningPrefab"] = AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath("com_RangeAim_3x3"));

        SerializedObject serialized = new SerializedObject(skill);
        foreach (KeyValuePair<string, object> field in fields)
            SetProperty(serialized, field.Key, field.Value);

        CopyFromTemplate(serialized, LineAimTemplatePath, "targetLayers");
        if (spec.Aim != KitAim.None)
        {
            SetProperty(serialized, "aimable", true);
            SetProperty(serialized, "releaseToCast", true);
            CopyFromTemplate(serialized, spec.Aim == KitAim.Ground ? GroundAimTemplatePath : LineAimTemplatePath, "aimIndicatorPrefab");
            if (spec.Aim == KitAim.Ground)
                CopyFromTemplate(serialized, GroundAimTemplatePath, "rangeIndicatorPrefab");
        }

        WriteEffects(serialized.FindProperty("targetEffects"), spec.Target);
        WriteEffects(serialized.FindProperty("selfEffects"), spec.Self);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(skill);
        return skill;
    }

    private static void CopyFromTemplate(SerializedObject target, string templatePath, string propertyName)
    {
        Object template = AssetDatabase.LoadMainAssetAtPath(templatePath);
        if (template == null)
        {
            Report.Add($"WARN template {templatePath} missing for '{propertyName}'.");
            return;
        }

        target.CopyFromSerializedProperty(new SerializedObject(template).FindProperty(propertyName));
    }

    private static void WriteEffects(SerializedProperty array, StatusEffectSpec[] effects)
    {
        array.arraySize = effects.Length;
        for (int index = 0; index < effects.Length; index++)
        {
            SerializedProperty entry = array.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("type").enumValueIndex = (int)effects[index].type;
            entry.FindPropertyRelative("magnitude").floatValue = effects[index].magnitude;
            entry.FindPropertyRelative("duration").floatValue = effects[index].duration;
        }
    }

    private static StatusEffectVisualCatalog SetupStatusCatalog()
    {
        EnsureFolder("Assets/GameData/Status");
        StatusEffectVisualCatalog catalog = AssetDatabase.LoadAssetAtPath<StatusEffectVisualCatalog>(StatusCatalogPath);
        if (catalog != null)
            return catalog;

        catalog = ScriptableObject.CreateInstance<StatusEffectVisualCatalog>();
        AssetDatabase.CreateAsset(catalog, StatusCatalogPath);
        (StatusEffectType Type, string Prefab, float Height)[] entries =
        {
            (StatusEffectType.Stun, "Buff_Stun", 0.35f),
            (StatusEffectType.Slow, "Buff_Slow", 0f),
            (StatusEffectType.Taunt, "Buff_Taunt", 0.35f),
            (StatusEffectType.Shield, "Buff_Passive_HolyShield", 0f),
            (StatusEffectType.DamageReduction, "Buff_ItemFX_HeavyArmor", 0f),
            (StatusEffectType.DamageOverTime, "Buff_poisonBuff", 0f),
            (StatusEffectType.AttackUp, "Buff_ATTUp", 0f),
            (StatusEffectType.Heal, "Buff_ConsHeal", 0f)
        };

        SerializedObject serialized = new SerializedObject(catalog);
        SerializedProperty array = serialized.FindProperty("entries");
        array.arraySize = entries.Length;
        for (int index = 0; index < entries.Length; index++)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath(entries[index].Prefab));
            if (prefab == null)
                Report.Add($"ERROR status VFX {entries[index].Prefab} not found.");

            SerializedProperty entry = array.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("type").enumValueIndex = (int)entries[index].Type;
            entry.FindPropertyRelative("prefab").objectReferenceValue = prefab;
            entry.FindPropertyRelative("localPosition").vector3Value = new Vector3(0f, entries[index].Height, 0f);
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(catalog);
        Report.Add("StatusEffectVisualCatalog created.");
        return catalog;
    }

    /// <summary>CharacterStatus + CharacterStatusView on the prefab root (skipped when already there).</summary>
    private static void AddStatusComponents(string prefabPath, StatusEffectVisualCatalog catalog)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (asset == null)
        {
            Report.Add($"ERROR prefab not found: {prefabPath}");
            return;
        }

        if (asset.GetComponent<CharacterStatus>() != null && asset.GetComponent<CharacterStatusView>() != null)
            return;

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            CharacterStatus status = EnsureComponent<CharacterStatus>(root);
            CharacterStatusView view = EnsureComponent<CharacterStatusView>(root);
            SetObjectFields(view, new Dictionary<string, object> { ["catalog"] = catalog, ["status"] = status });
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Report.Add($"{System.IO.Path.GetFileName(prefabPath)}: + CharacterStatus, CharacterStatusView.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
