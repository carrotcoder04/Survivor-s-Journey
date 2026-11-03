using Gameplay.UI;
using Network.Photon;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Battle HUD skin from the Clone atlas: empty spell frames on the four skill buttons, the aim pad on the basic
/// attack, and the health / mana potion buttons; adds PlayerPotions to Player.prefab. Layout and button logic stay
/// as they are. Idempotent: run again after editing the values below.
/// </summary>
public static partial class GameplayVerticalSliceSetup
{
    private const string AtlasRoot = "Assets/Clone/PhysicsMaterial2D/Resources/atlas";
    private static readonly Vector2 ManaPotionPosition = new Vector2(240f, -430f);
    private static readonly Vector2 HealthPotionPosition = new Vector2(380f, -430f);
    // Skill buttons orbit the basic attack; far enough that they clear its range ring.
    private const float SkillOrbitRadius = 225f;
    private static readonly Vector2 AutoTogglePosition = new Vector2(895f, 70f);
    private static readonly Vector2 MoveJoystickPosition = new Vector2(-690f, -225f);

    [MenuItem("Tools/Gameplay/Apply Battle HUD Skin")]
    public static void ApplyBattleHudSkin()
    {
        Report.Clear();
        AddPlayerPotions();

        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != MultiplayerScenePath)
            scene = EditorSceneManager.OpenScene(MultiplayerScenePath, OpenSceneMode.Single);

        GameObject hud = GameObject.Find("GameplayHUD");
        if (hud == null)
        {
            Report.Add("ERROR GameplayHUD not found in the Multiplayer scene.");
            FinishRun("Battle HUD skin");
            return;
        }

        Font font = null;
        foreach (SkillButtonView view in hud.GetComponentsInChildren<SkillButtonView>(true))
        {
            if (view.CombatSlot == PlayerCombat.BasicAttackSlot)
                SkinBasicAttack(view.transform);
            else
                SkinSkillButton(view.transform);

            Text text = view.GetComponentInChildren<Text>(true);
            if (font == null && text != null)
                font = text.font;
        }

        CircleLayoutGroup orbit = hud.GetComponentInChildren<CircleLayoutGroup>(true);
        if (orbit != null)
        {
            orbit.radius = SkillOrbitRadius;
            EditorUtility.SetDirty(orbit);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)orbit.transform);
            Report.Add($"SkillOrbit radius {SkillOrbitRadius}");
        }

        EnsureMoveJoystick(hud.transform);
        EnsureAutoToggle(hud.transform, font);
        EnsurePotionButton(hud.transform, "ManaPotion", PotionKind.Mana, "ItemIcon_649", ManaPotionPosition, font);
        EnsurePotionButton(hud.transform, "HealthPotion", PotionKind.Health, "ItemIcon_650", HealthPotionPosition, font);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        FinishRun("Battle HUD skin");
    }

    private static void SkinSkillButton(Transform button)
    {
        Image frame = button.Find("SkillIconPlaceholder")?.GetComponent<Image>();
        if (frame == null)
        {
            Report.Add($"WARN {button.name}: SkillIconPlaceholder missing.");
            return;
        }

        // The empty frame is the button face; skills have no icons yet (SkillButtonView keeps tinting it).
        SetSprite(frame, "btn_spellEpt", new Vector2(100f, 100f));
        Image overlay = button.Find("CooldownOverlay")?.GetComponent<Image>();
        if (overlay != null)
            ((RectTransform)overlay.transform).sizeDelta = new Vector2(74f, 74f);
        Report.Add($"{button.name}: btn_spellEpt");
    }

    private static void SkinBasicAttack(Transform button)
    {
        Image pad = button.Find("AttackIconPlaceholder")?.GetComponent<Image>();
        if (pad != null)
        {
            SetSprite(pad, "btn_aimPad_Manual_94x94", new Vector2(160f, 160f));
            Button control = button.GetComponent<Button>();
            if (control != null)
            {
                control.targetGraphic = pad;
                control.transition = Selectable.Transition.SpriteSwap;
                SpriteState state = control.spriteState;
                state.pressedSprite = LoadAtlasSprite("btn_aimPadClick_Manual_94x94");
                control.spriteState = state;
                EditorUtility.SetDirty(control);
            }
        }

        Image range = button.Find("AttackBorder")?.GetComponent<Image>();
        if (range != null)
            SetSprite(range, "btn_padRange_184x184", new Vector2(250f, 250f));
        Report.Add($"{button.name}: btn_aimPad_Manual + btn_padRange");
    }

    private static void EnsurePotionButton(Transform hud, string name, PotionKind kind, string iconSprite, Vector2 position, Font font)
    {
        Transform root = hud.Find(name);
        if (root == null)
        {
            root = new GameObject(name, typeof(RectTransform)).transform;
            root.SetParent(hud, false);
        }

        root.gameObject.layer = hud.gameObject.layer;
        RectTransform rect = (RectTransform)root;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(100f, 100f);

        Image frame = EnsureComponent<Image>(root.gameObject);
        SetSprite(frame, "btn_item", new Vector2(100f, 100f));

        Image icon = EnsureChildImage(root, "Icon", iconSprite, new Vector2(58f, 58f), Vector2.zero);
        icon.raycastTarget = false;

        Image cooldown = EnsureChildImage(root, "Cooldown", "btn_itemCoolDown", new Vector2(100f, 100f), Vector2.zero);
        cooldown.raycastTarget = false;
        cooldown.type = Image.Type.Filled;
        cooldown.fillMethod = Image.FillMethod.Radial360;
        cooldown.fillOrigin = (int)Image.Origin360.Top;
        cooldown.fillClockwise = false;
        cooldown.fillAmount = 0f;

        Image countBackground = EnsureChildImage(root, "CountBG", "btn_itemTimeBG", new Vector2(50f, 30f), new Vector2(0f, -66f));
        countBackground.raycastTarget = false;
        countBackground.preserveAspect = false;

        Transform countTransform = countBackground.transform.Find("Count");
        if (countTransform == null)
        {
            countTransform = new GameObject("Count", typeof(RectTransform)).transform;
            countTransform.SetParent(countBackground.transform, false);
        }

        RectTransform countRect = (RectTransform)countTransform;
        countRect.anchorMin = Vector2.zero;
        countRect.anchorMax = Vector2.one;
        countRect.offsetMin = countRect.offsetMax = Vector2.zero;
        Text count = EnsureComponent<Text>(countTransform.gameObject);
        if (font != null)
            count.font = font;
        count.fontSize = 22;
        count.alignment = TextAnchor.MiddleCenter;
        count.color = new Color(1f, 0.85f, 0.2f);
        count.raycastTarget = false;
        count.text = "10";

        PotionButtonView view = EnsureComponent<PotionButtonView>(root.gameObject);
        view.Configure(kind, icon, count, cooldown);
        EditorUtility.SetDirty(view);
        Report.Add($"{name}: btn_item + {iconSprite} at {position}");
    }

    /// <summary>
    /// Fixed movement joystick: an invisible touch area (bigger than the art, easier to grab) with the range ring
    /// as the base and the cross pad as the knob.
    /// </summary>
    private static void EnsureMoveJoystick(Transform hud)
    {
        Transform root = hud.Find("MoveJoystick");
        if (root == null)
        {
            root = new GameObject("MoveJoystick", typeof(RectTransform)).transform;
            root.SetParent(hud, false);
        }

        root.gameObject.layer = hud.gameObject.layer;
        RectTransform rect = (RectTransform)root;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = MoveJoystickPosition;
        rect.sizeDelta = new Vector2(380f, 380f);

        Image touchArea = EnsureComponent<Image>(root.gameObject);
        touchArea.sprite = null;
        touchArea.color = new Color(1f, 1f, 1f, 0f);
        touchArea.raycastTarget = true;
        EditorUtility.SetDirty(touchArea);

        Image ring = EnsureChildImage(root, "Base", "btn_padRange_184x184", new Vector2(260f, 260f), Vector2.zero);
        ring.raycastTarget = false;
        Image knob = EnsureChildImage(root, "Knob", "btn_pad_80x80", new Vector2(150f, 150f), Vector2.zero);
        knob.raycastTarget = false;

        MoveJoystickView view = EnsureComponent<MoveJoystickView>(root.gameObject);
        view.Configure((RectTransform)knob.transform, knob, LoadAtlasSprite("btn_pad_80x80"), LoadAtlasSprite("btn_padClick"), 90f);
        EditorUtility.SetDirty(view);
        Report.Add($"MoveJoystick at {MoveJoystickPosition}");
    }

    /// <summary>Small "AUTO" toggle above the skill cluster: check box, check mark (on) and a label.</summary>
    private static void EnsureAutoToggle(Transform hud, Font font)
    {
        Transform root = hud.Find("AutoBattleToggle");
        if (root == null)
        {
            root = new GameObject("AutoBattleToggle", typeof(RectTransform)).transform;
            root.SetParent(hud, false);
        }

        root.gameObject.layer = hud.gameObject.layer;
        RectTransform rect = (RectTransform)root;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = AutoTogglePosition;
        rect.sizeDelta = new Vector2(64f, 64f);

        Image box = EnsureComponent<Image>(root.gameObject);
        SetSprite(box, "UI_autoCastCheckBox", new Vector2(64f, 64f));
        Button button = EnsureComponent<Button>(root.gameObject);
        button.targetGraphic = box;
        EditorUtility.SetDirty(button);

        Image check = EnsureChildImage(root, "Check", "UI_autoCastCheck", new Vector2(52f, 52f), Vector2.zero);
        check.raycastTarget = false;

        Transform labelTransform = root.Find("Label");
        if (labelTransform == null)
        {
            labelTransform = new GameObject("Label", typeof(RectTransform)).transform;
            labelTransform.SetParent(root, false);
        }

        RectTransform labelRect = (RectTransform)labelTransform;
        labelRect.anchorMin = labelRect.anchorMax = new Vector2(0.5f, 0.5f);
        labelRect.anchoredPosition = new Vector2(0f, -46f);
        labelRect.sizeDelta = new Vector2(100f, 28f);
        Text label = EnsureComponent<Text>(labelTransform.gameObject);
        if (font != null)
            label.font = font;
        label.text = "TỰ ĐỘNG";
        label.fontSize = 20;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = new Color(1f, 0.85f, 0.2f);
        label.raycastTarget = false;

        AutoBattleToggleView view = EnsureComponent<AutoBattleToggleView>(root.gameObject);
        view.Configure(button, check.gameObject);
        EditorUtility.SetDirty(view);
        Report.Add($"AutoBattleToggle at {AutoTogglePosition}");
    }

    private static Image EnsureChildImage(Transform parent, string name, string sprite, Vector2 size, Vector2 position)
    {
        Transform child = parent.Find(name);
        if (child == null)
        {
            child = new GameObject(name, typeof(RectTransform)).transform;
            child.SetParent(parent, false);
        }

        child.gameObject.layer = parent.gameObject.layer;
        RectTransform rect = (RectTransform)child;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        Image image = EnsureComponent<Image>(child.gameObject);
        SetSprite(image, sprite, size);
        return image;
    }

    private static void SetSprite(Image image, string sprite, Vector2 size)
    {
        Sprite loaded = LoadAtlasSprite(sprite);
        if (loaded == null)
            Report.Add($"ERROR atlas sprite {sprite} not found.");

        image.sprite = loaded;
        image.type = Image.Type.Simple;
        image.preserveAspect = true;
        image.color = Color.white;
        ((RectTransform)image.transform).sizeDelta = size;
        EditorUtility.SetDirty(image);
    }

    private static Sprite LoadAtlasSprite(string name)
    {
        return AssetDatabase.LoadAssetAtPath<Sprite>($"{AtlasRoot}/{name}.asset");
    }

    /// <summary>PlayerPotions on the Player.prefab root; the class variants inherit it.</summary>
    private static void AddPlayerPotions()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (asset == null || asset.GetComponent<PlayerPotions>() != null)
            return;

        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            EnsureComponent<PlayerPotions>(root);
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Report.Add("Player.prefab: + PlayerPotions.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
