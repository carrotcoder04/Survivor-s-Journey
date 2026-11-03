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
    private const string LineAimTemplatePath = "Assets/GameData/Skills/Hero1/Skill 2.asset";
    private const string GroundAimTemplatePath = "Assets/GameData/Skills/Hero1/Skill 4.asset";
    private const string BatterySumPath = "Assets/Clone/PhysicsMaterial2D/Resources/prefabs/avatar/BatterySum.prefab";

    /// <summary>
    /// Seconds from the cast to the frame of the shoot clip (HeroShootAttackStand, 8 frames at 12 fps) where the hand lets go of the
    /// bow. Shared by the basic attack and all four skills: Release Delay for projectiles, Hit Delay for the rest (zone, summon);
    /// the hit, the shot and the VFX wait this long.
    /// Change it, then run Tools/Gameplay/Apply Marksman Release Delay to push it to the existing assets.
    /// </summary>
    private const float MarksmanReleaseDelay = 0.5f;

    /// <summary>Length of the shoot clip, so the pose plays through the release and the recoil.</summary>
    private const float MarksmanCastDuration = 0.67f;


    /// <summary>Names shown in game (skill buttons) for each kit skill id.</summary>
    private static readonly Dictionary<string, string> KitDisplayNames = new Dictionary<string, string>
    {
        ["Marksman_FireArrow"] = "Tên lửa",
        ["Marksman_ElecFan"] = "Quạt tên điện",
        ["Marksman_BatterySum"] = "Trụ điện",
        ["Marksman_ElecFall"] = "Sét giáng",
        ["Marksman_FireSnipe"] = "Tên phượng hoàng",
        ["Fighter_BasicSlash"] = "Chém",
        ["Fighter_DashSlash"] = "Lao chém",
        ["Fighter_WarCry"] = "Chiến hống",
        ["Fighter_StunSlash"] = "Chém choáng",
        ["Fighter_MutiSlash"] = "Liên hoàn trảm",
        ["Tank_Slash"] = "Chém khiên",
        ["Tank_StoneWall"] = "Tường đá",
        ["Tank_Quake"] = "Động đất",
        ["Tank_EarthArmor"] = "Giáp đất",
        ["Tank_EarthBurst"] = "Vụ nổ trái đất"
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

    /// <summary>Pushes MarksmanReleaseDelay / MarksmanCastDuration to the existing Marksman skill assets (Skill 0..4).</summary>
    [MenuItem("Tools/Gameplay/Apply Marksman Release Delay")]
    public static void ApplyMarksmanReleaseDelay()
    {
        Report.Clear();
        for (int slot = 0; slot < PlayerCombat.SlotCount; slot++)
        {
            string path = $"{ClassSkillRoot}/Marksman/Skill {slot}.asset";
            SkillDefinition skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
            if (skill == null)
            {
                Report.Add($"ERROR {path} is missing.");
                continue;
            }

            SerializedObject serialized = new SerializedObject(skill);
            SetProperty(serialized, skill.IsProjectile ? "releaseDelay" : "hitDelay", MarksmanReleaseDelay);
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
                // Neture_Arrow's sprite and Player_Marksman's SkillPos are each turned 90°, so 180 points the tip along the flight.
                // Every Marksman skill leaves the bow at MarksmanReleaseDelay (projectiles: Release Delay, others: Hit Delay).
                Basic("Marksman_FireArrow", "Neture_Arrow", Fields(
                    ("projectileSpeed", 5f), ("projectileRange", 2.5f), ("maxTargets", 1), ("autoAimRange", 2f), ("hitRadius", 0.15f),
                    ("localEulerAngles", new Vector3(0f, 0f, 180f)),
                    ("releaseDelay", MarksmanReleaseDelay), ("castDuration", MarksmanCastDuration))),
                // 5 electric arrows fanned over 45°; Hunt_ElecArrow's bullet uses Local alignment so each tip follows its flight.
                // The 45° cone indicator (about 1 unit long, apex at its pivot) is stretched to the 2.5 range.
                Skill("Marksman_ElecFan", "Hunt_ElecArrow", 1, KitAim.Line, Fields(
                    ("projectileSpeed", 5f), ("projectileRange", 2.5f), ("hitRadius", 0.15f), ("maxTargets", 1),
                    ("projectileCount", 5), ("projectileSpreadAngle", 45f),
                    ("localEulerAngles", new Vector3(0f, 0f, 180f)),
                    ("releaseDelay", MarksmanReleaseDelay), ("castDuration", MarksmanCastDuration),
                    ("aimIndicatorPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath("com_aimAngle45_5block"))),
                    ("aimIndicatorRadius", 0f), ("aimIndicatorScale", 2.5f))),
                // Server spawns a networked BatterySum turret on the aimed spot; for 8s it shoots the closest enemy within
                // 1.8 units every 0.6s (the server picks the target and deals the damage, clients only draw the shots).
                Skill("Marksman_BatterySum", null, 2, KitAim.Ground, Fields(
                    ("targetRange", 1f), ("baseDamage", 8f), ("summonDuration", 8f), ("maxTargets", 1),
                    ("zoneTickInterval", 0.6f), ("turretRange", 1.8f), ("turretShotSpeed", 5f), ("turretShotRange", 2.2f),
                    ("turretShotHitRadius", 0.12f), ("turretShotVfx", "Hunt_ElecArrow"),
                    // Same tip turn as the fan arrows (180) plus SkillPos's 90, which the turret shot does not have.
                    ("turretShotEulerAngles", new Vector3(0f, 0f, 270f)),
                    ("hitDelay", MarksmanReleaseDelay), ("castDuration", MarksmanCastDuration), ("warningPrefab", null),
                    ("summonPrefab", MakeNetworked(BatterySumPath, root => EnsureComponent<Summon>(root))))),
                Skill("Marksman_ElecFall", "Hunt_ElecFall", 3, KitAim.Ground, Fields(
                    ("hitShape", (int)SkillHitShape.Zone), ("targetRange", 1f), ("hitRadius", 0.45f), ("zoneDuration", 3f),
                    ("zoneTickInterval", 0.3f), ("baseDamage", 12f),
                    ("hitDelay", MarksmanReleaseDelay), ("castDuration", MarksmanCastDuration), ("warningPrefab", null))),
                // Piercing phoenix; its bullet particle uses Local alignment so the head turns with the flight.
                Skill("Marksman_FireSnipe", "Earth_Phoenix", 4, KitAim.Line, Fields(
                    ("projectileSpeed", 5f), ("projectileRange", 4f), ("hitRadius", 0.4f), ("maxTargets", 0),
                    ("localEulerAngles", new Vector3(0f, 0f, 180f)),
                    ("releaseDelay", MarksmanReleaseDelay), ("castDuration", MarksmanCastDuration)),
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
                // War cry: the brawler's sustain between the dash and the stun: +35% attack and a shield (15% max HP) for 6s.
                Skill("Fighter_WarCry", "Samuri_FireShield", 2, KitAim.None, Fields(
                    ("hitShape", (int)SkillHitShape.Self), ("baseDamage", 0f), ("anchor", (int)SkillVisualAnchor.CharacterRoot)),
                    self: Effects((StatusEffectType.AttackUp, 0.35f, 6f), (StatusEffectType.Shield, 0.15f, 6f))),
                Skill("Fighter_StunSlash", "Samuri_StunSlash", 3, KitAim.None, Fields(
                    ("hitShape", (int)SkillHitShape.Cone), ("coneAngle", 100f), ("hitRadius", 0.5f), ("autoAimRange", 0.7f)),
                    target: Effects((StatusEffectType.Stun, 1f, 1f))),
                Skill("Fighter_MutiSlash", "Samuri_MutiSlash", 4, KitAim.None, Fields(
                    ("chainCount", 6), ("chainSpacing", 0f), ("chainInterval", 0.15f), ("chainStartRadius", 0f), ("hitRadius", 0.5f),
                    ("baseDamage", 20f)))
            }
        };

        yield return TankKit();
    }

    /// <summary>Đỡ đòn (Tank): earth support kit — stone wall, earthquake, team armor, earth burst.</summary>
    private static ClassKit TankKit()
    {
        return new ClassKit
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
                // Stone wall across the aim, up to 0.7 in front: enemies cannot walk or strike through it (StoneBarrier).
                // One rock pillar (earth_Wall, stands 4.8s) per piece: 2 at level 1, one more per level (5 at level 4).
                Skill("Tank_StoneWall", null, 1, KitAim.Ground, Fields(
                    ("targetRange", 0.7f), ("baseDamage", 0f), ("targetLayers", 0), ("summonDuration", 4.8f),
                    ("summonCount", 2), ("summonCountPerLevel", 1), ("summonSpacing", 0.2f),
                    ("summonPrefab", EnsureStoneWallPrefab()))),
                // Earthquake around the Tank for 3s: damage every 0.5s and a short slow.
                Skill("Tank_Quake", "Earth_Quake", 2, KitAim.None, Fields(
                    ("hitShape", (int)SkillHitShape.Zone), ("zoneDuration", 3f), ("zoneTickInterval", 0.5f), ("hitRadius", 0.9f),
                    ("baseDamage", 10f), ("anchor", (int)SkillVisualAnchor.CharacterRoot)),
                    target: Effects((StatusEffectType.Slow, 0.4f, 0.6f))),
                // Armor for the Tank and every ally within 1.2: incoming damage -35% for 6s.
                Skill("Tank_EarthArmor", "Earth_RangeShield", 3, KitAim.None, Fields(
                    ("hitShape", (int)SkillHitShape.Self), ("baseDamage", 0f), ("allyRadius", 1.2f),
                    ("anchor", (int)SkillVisualAnchor.CharacterRoot)),
                    self: Effects((StatusEffectType.DamageReduction, 0.35f, 6f))),
                // Earth burst: a ring of big rock spikes (Earth_CypherBust, about 0.7 radius) bursts around the Tank,
                // hits, pushes back and stuns.
                Skill("Tank_EarthBurst", "Earth_CypherBust", 4, KitAim.None, AroundSelf(0.8f),
                    target: Effects((StatusEffectType.Knockback, 0.4f, 0f), (StatusEffectType.Stun, 1f, 1f)))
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
            // Files are named by slot (Skill 0 = basic attack); the kit's Asset name stays the display name.
            SkillDefinition skill = CreateKitSkill($"{folder}/Skill {slot}.asset", kit.Skills[slot], kit);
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
        WriteKitSkill(skill, spec, kit);
        return skill;
    }

    /// <summary>Writes a kit spec onto <paramref name="skill"/> (fields the spec does not name keep their value).</summary>
    private static void WriteKitSkill(SkillDefinition skill, KitSkill spec, ClassKit kit)
    {
        // No VFX = the skill shows itself another way (a summon is its own visual).
        GameObject vfx = string.IsNullOrEmpty(spec.Vfx) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath(spec.Vfx));
        if (vfx == null && !string.IsNullOrEmpty(spec.Vfx))
            Report.Add($"ERROR {spec.Asset}: VFX {spec.Vfx} not found.");

        // The asset id stays English (code, logs); players see the Vietnamese name.
        string displayName = KitDisplayNames.TryGetValue(spec.Asset, out string vietnamese) ? vietnamese : spec.Asset;
        var fields = new Dictionary<string, object>(spec.Fields) { ["displayName"] = displayName, ["visualPrefab"] = vfx };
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
        // Template first so a kit can override targetLayers (0 = hits nobody).
        CopyFromTemplate(serialized, LineAimTemplatePath, "targetLayers");
        foreach (KeyValuePair<string, object> field in fields)
            SetProperty(serialized, field.Key, field.Value);

        if (spec.Aim != KitAim.None)
        {
            SetProperty(serialized, "aimable", true);
            SetProperty(serialized, "releaseToCast", true);
            if (!fields.ContainsKey("aimIndicatorPrefab"))
                CopyFromTemplate(serialized, spec.Aim == KitAim.Ground ? GroundAimTemplatePath : LineAimTemplatePath, "aimIndicatorPrefab");
            if (spec.Aim == KitAim.Ground)
                CopyFromTemplate(serialized, GroundAimTemplatePath, "rangeIndicatorPrefab");
        }

        WriteEffects(serialized.FindProperty("targetEffects"), spec.Target);
        WriteEffects(serialized.FindProperty("selfEffects"), spec.Self);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(skill);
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
