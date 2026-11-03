using System.Collections.Generic;
using Cinemachine;
using Gameplay;
using Gameplay.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Menu: Tools > Map > Build Battle Map (W1 Crypt)
/// Dựng map trận đấu "Hầm mộ" từ tile W1 trong Clone (atlas World.png, ô 20px = 0.2 unit) vào scene Multiplayer:
/// sàn, tường (mặt trên tự ghép góc/cạnh + mặt tường phía dưới), hồ nước, thảm rêu, tượng/thùng/nến; collider gộp theo hàng
/// cho tường và nước (PlayerMovement trượt theo collider tĩnh), giới hạn camera Cinemachine và vùng sinh quái (BattleMapBounds).
/// Sửa bố cục ở mảng Layout rồi chạy lại menu; map cũ (root "BattleMap") bị thay thế, prefab lưu ở Assets/Prefabs/Maps.
/// </summary>
public static class BattleMapSetup
{
    private const string MultiplayerScenePath = "Assets/Scenes/Multiplayer.unity";
    private const string PrefabFolder = "Assets/Prefabs/Maps";
    private const string PrefabPath = PrefabFolder + "/BattleMap_W1_Crypt.prefab";
    private const string AtlasFolder = "Assets/Clone/PhysicsMaterial2D/Resources/atlas/";
    private const string RootName = "BattleMap";
    private const float Tile = 0.2f;
    private const int Seed = 1201;
    private const int IgnoreRaycastLayer = 2;

    private const int FloorOrder = -1000;
    private const int WaterOrder = -990;
    private const int CarpetOrder = -980;
    private const int WallFaceOrder = -960;
    private const int BorderOrder = -950;

    // # tường, . sàn, ~ nước, , thảm rêu, S tượng, b thùng, c nến. Hàng đầu là phía bắc; tâm map là gốc toạ độ (lõi phòng thủ).
    // Ô ngay dưới một ô tường có sàn bên dưới sẽ thành mặt tường (chặn đi). Khối tường nên dày ít nhất 2 ô để ghép đúng hình.
    private static readonly string[] Layout =
    {
        "################################################################",
        "################################################################",
        "################################################################",
        "##......######....................................######......##",
        "##.bb...######....................................######...bb.##",
        "##............,,,,,,,,,,......................b...............##",
        "##...~~~~~~~..,,,,,,,,,,......................................##",
        "##...~~~~~~~..,,,,,,,,,,.............................~~~~~~...##",
        "##...~~~~~~~..,,,,,,,,,,.............................~~~~~~...##",
        "##...~~~~~~~...............####..####................~~~~~~...##",
        "##...~~~~~~~...............####..####................~~~~~~...##",
        "##..................##....................##..................##",
        "##..................##.......c....c.......##..................##",
        "##............................................................##",
        "####........................................................####",
        "####........##..............................................####",
        "####........##..............................................####",
        "####.....................S............S.....................####",
        "##........................,,,,,,,,,,,,........................##",
        "##................c.......,,,,,,,,,,,,........................##",
        "##........................,,,,,,,,,,,,........................##",
        "##........................,,,,,,,,,,,,........................##",
        "##........................,,,,,,,,,,,,........................##",
        "##........................,,,,,,,,,,,,........................##",
        "##........................,,,,,,,,,,,,........................##",
        "##........................,,,,,,,,,,,,.......c................##",
        "##.......................S............S.......................##",
        "####........................................................####",
        "####..............................................##........####",
        "####..............................................##........####",
        "####........................................................####",
        "##..................##....................##..................##",
        "##..................##.......c....c.......##..................##",
        "##............................................................##",
        "##...~~~~~~................####..####...............~~~~~~~...##",
        "##...~~~~~~................####..####...............~~~~~~~...##",
        "##...~~~~~~.........................................~~~~~~~...##",
        "##...~~~~~~.............................,,,,,,,,,,..~~~~~~~...##",
        "##..............b.......................,,,,,,,,,,..~~~~~~~...##",
        "##......................................,,,,,,,,,,............##",
        "##.b....######....................................######....b.##",
        "##......######....................................######......##",
        "################################################################",
        "################################################################",
    };

    private static readonly (string Name, int Weight)[] FloorSprites =
    {
        ("floor-W1floor_1", 60), ("floor-W1floor_3", 14), ("floor-W1floor_4", 14), ("floor-W1floor_7", 4),
        ("floor-W1floor_2", 2), ("floor-W1floor_5", 2), ("floor-W1floor_6", 2), ("floor-W1floor_8", 2),
    };

    private static readonly (string Name, int Weight)[] WallFaceSprites =
    {
        ("wall-W1borderWall_3", 20), ("wall-W1borderWall_4", 20), ("wall-W1borderWall_5", 15), ("wall-W1borderWall_6", 15),
        ("wall-W1borderWall_7", 10), ("wall-W1borderWall_8", 10), ("wall-W1borderWall_1", 5), ("wall-W1borderWall_2", 5),
    };

    private static readonly string[] StatueSprites = { "W1_Deco-W1_deco1_1", "W1_Deco-W1_deco1_4", "W1_Deco-W1_deco3_1", "W1_Deco-W1_deco3_2" };
    private static readonly string[] CrateSprites = { "W1_Deco-W1_deco2_1", "W1_Deco-W1_deco2_2", "W1_Deco-W1_deco2_3", "W1_Deco-W1_deco2_4", "W1_Deco-W1_deco2_5" };
    private const string CandleSprite = "W1_Deco-W1_deco5_1";

    private static int Width => Layout[0].Length;
    private static int Height => Layout.Length;

    [MenuItem("Tools/Map/Build Battle Map (W1 Crypt)")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        foreach (string row in Layout)
        {
            if (row.Length != Width)
                throw new System.InvalidOperationException("[BattleMap] Mọi hàng trong Layout phải dài bằng nhau.");
        }

        var scene = EditorSceneManager.OpenScene(MultiplayerScenePath, OpenSceneMode.Single);
        foreach (var existing in scene.GetRootGameObjects())
        {
            if (existing.name == RootName)
                Object.DestroyImmediate(existing);
        }

        var random = new System.Random(Seed);
        bool[,] wallFace = FindWallFaces();
        var root = new GameObject(RootName);

        var floor = Child(root.transform, "Floor");
        var water = Child(root.transform, "Water");
        var carpet = Child(root.transform, "Carpet");
        var faces = Child(root.transform, "WallFaces");
        var borders = Child(root.transform, "Walls");
        var props = Child(root.transform, "Props");

        for (int r = 0; r < Height; r++)
        {
            for (int c = 0; c < Width; c++)
            {
                char cell = At(c, r);
                if (cell == '#')
                {
                    PlaceTile(borders, "border-W1border_" + BorderPiece(c, r), c, r, BorderOrder);
                    continue;
                }

                PlaceTile(floor, Pick(FloorSprites, random), c, r, FloorOrder);
                if (wallFace[c, r])
                    PlaceTile(faces, Pick(WallFaceSprites, random), c, r, WallFaceOrder);
                else if (cell == '~')
                    PlaceTile(water, "water-Water_" + EdgePiece(c, r, '~', random), c, r, WaterOrder);
                else if (cell == ',')
                    PlaceTile(carpet, "deco-W1deco1_" + CarpetPiece(c, r), c, r, CarpetOrder);
                else if (cell == 'S')
                    Prop(props, StatueSprites[random.Next(StatueSprites.Length)], c, r, new Vector2(0.14f, 0.08f));
                else if (cell == 'b')
                    Prop(props, CrateSprites[random.Next(CrateSprites.Length)], c, r, new Vector2(0.16f, 0.1f));
                else if (cell == 'c')
                    Prop(props, CandleSprite, c, r, new Vector2(0.12f, 0.06f));
            }
        }

        CreateCollision(root.transform, wallFace);
        var bounds = root.AddComponent<BattleMapBounds>();
        SetRect(bounds, "walkableArea", WalkableArea(wallFace));
        var cameraBounds = CreateCameraBounds(root.transform);

        if (!AssetDatabase.IsValidFolder(PrefabFolder))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Maps");
        PrefabUtility.SaveAsPrefabAssetAndConnect(root, PrefabPath, InteractionMode.AutomatedAction);

        ConfineCamera(cameraBounds);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root;
        Debug.Log($"[BattleMap] Built {Width}x{Height} W1 crypt map in {MultiplayerScenePath} (prefab: {PrefabPath}).", root);
    }

    private static char At(int c, int r) => c < 0 || r < 0 || c >= Width || r >= Height ? '#' : Layout[r][c];

    private static bool IsWall(int c, int r) => At(c, r) == '#';

    private static Vector2 CellCenter(int c, int r) => new Vector2((c - Width / 2f + 0.5f) * Tile, (Height / 2f - r - 0.5f) * Tile);

    /// <summary>Ô không phải tường nằm ngay dưới một ô tường: vẽ mặt tường và chặn đi.</summary>
    private static bool[,] FindWallFaces()
    {
        var faces = new bool[Width, Height];
        for (int r = 1; r < Height; r++)
        {
            for (int c = 0; c < Width; c++)
                faces[c, r] = !IsWall(c, r) && IsWall(c, r - 1);
        }

        return faces;
    }

    /// <summary>Tên mảnh mặt trên tường theo các phía có sàn (tên tile: cạnh có viền gạch là phía hở).</summary>
    private static string BorderPiece(int c, int r)
    {
        bool n = !IsWall(c, r - 1), s = !IsWall(c, r + 1), w = !IsWall(c - 1, r), e = !IsWall(c + 1, r);
        int open = (n ? 1 : 0) + (s ? 1 : 0) + (w ? 1 : 0) + (e ? 1 : 0);
        if (open == 0)
        {
            bool nw = !IsWall(c - 1, r - 1), ne = !IsWall(c + 1, r - 1), sw = !IsWall(c - 1, r + 1), se = !IsWall(c + 1, r + 1);
            int diagonals = (nw ? 1 : 0) + (ne ? 1 : 0) + (sw ? 1 : 0) + (se ? 1 : 0);
            if (diagonals != 1)
                return "center";
            // Góc trong của bộ W1 đặt tên theo góc phòng mà nó nằm, ngược với phía hở.
            if (sw) return "inCorner_rightUp";
            if (se) return "inCorner_leftUp";
            if (nw) return "inCorner_rightDown";
            return "inCorner_leftDown";
        }

        if (open == 1)
            return n ? "up" : s ? "down" : w ? "left" : "right";
        if (open == 2 && (n || s) && (w || e))
            return "outCorner_" + (w ? "left" : "right") + (n ? "Up" : "Down");
        if (open == 2)
            return n ? "shuangtong_hor" : "shuangtong_ver";
        return open == 4 ? "single" : "single_" + (!n ? "up" : !s ? "down" : !w ? "left" : "right");
    }

    /// <summary>Mảnh nước: cạnh/góc theo phía có bờ (bộ nước có 4 biến thể cho cạnh và 8 cho ô giữa).</summary>
    private static string EdgePiece(int c, int r, char self, System.Random random)
    {
        string piece = EdgeName(c, r, self, "inCorner_");
        if (piece == "center")
            return "center_" + (1 + random.Next(8));
        return piece.Contains("_") ? piece : piece + "_" + (1 + random.Next(4));
    }

    private static string CarpetPiece(int c, int r) => EdgeName(c, r, ',', "inCorner_");

    private static string EdgeName(int c, int r, char self, string inCornerPrefix)
    {
        bool n = At(c, r - 1) != self, s = At(c, r + 1) != self, w = At(c - 1, r) != self, e = At(c + 1, r) != self;
        if ((n || s) && (w || e))
            return "outCorner_" + (w ? "left" : "right") + (n ? "Up" : "Down");
        if (n) return "up";
        if (s) return "down";
        if (w) return "left";
        if (e) return "right";
        if (At(c - 1, r - 1) != self) return inCornerPrefix + "leftUp";
        if (At(c + 1, r - 1) != self) return inCornerPrefix + "rightUp";
        if (At(c - 1, r + 1) != self) return inCornerPrefix + "leftDown";
        if (At(c + 1, r + 1) != self) return inCornerPrefix + "rightDown";
        return "center";
    }

    private static Transform Child(Transform parent, string name)
    {
        var child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    private static Sprite LoadSprite(string name)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(AtlasFolder + name + ".asset");
        if (sprite == null)
            Debug.LogWarning($"[BattleMap] Missing sprite {AtlasFolder}{name}.asset");
        return sprite;
    }

    private static void PlaceTile(Transform parent, string spriteName, int c, int r, int order)
    {
        var renderer = new GameObject(spriteName).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(parent, false);
        renderer.transform.localPosition = CellCenter(c, r);
        renderer.sprite = LoadSprite(spriteName);
        renderer.sortingOrder = order;
    }

    /// <summary>Vật trang trí đứng trên đáy ô, có collider nhỏ ở chân để nhân vật đi vòng.</summary>
    private static void Prop(Transform parent, string spriteName, int c, int r, Vector2 footSize)
    {
        var renderer = new GameObject(spriteName).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(parent, false);
        renderer.sprite = LoadSprite(spriteName);
        Vector2 foot = CellCenter(c, r) - new Vector2(0f, Tile / 2f);
        // Same depth scale as the actors (DepthSort): a player south of a statue draws over it, north of it behind it.
        renderer.sortingOrder = DepthSort.OrderAt(foot.y);
        float lift = renderer.sprite != null ? -renderer.sprite.bounds.min.y : 0f;
        renderer.transform.localPosition = foot + new Vector2(0f, lift);

        var collider = renderer.gameObject.AddComponent<BoxCollider2D>();
        collider.size = footSize;
        collider.offset = new Vector2(0f, -lift + footSize.y / 2f);
    }

    /// <summary>
    /// Tường, mặt tường và nước chặn đi; gộp các ô liền nhau trên cùng hàng thành một BoxCollider2D, rồi gộp tất cả vào
    /// một CompositeCollider2D để không còn mép nối giữa các hộp (nhân vật trượt dọc tường không bị móc lại).
    /// </summary>
    private static void CreateCollision(Transform root, bool[,] wallFace)
    {
        var collision = Child(root, "Collision").gameObject;
        collision.isStatic = true;
        var body = collision.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Static;
        var composite = collision.AddComponent<CompositeCollider2D>();
        composite.geometryType = CompositeCollider2D.GeometryType.Polygons;
        composite.generationType = CompositeCollider2D.GenerationType.Synchronous;
        for (int r = 0; r < Height; r++)
        {
            int c = 0;
            while (c < Width)
            {
                if (!Blocks(c, r, wallFace))
                {
                    c++;
                    continue;
                }

                int start = c;
                while (c < Width && Blocks(c, r, wallFace))
                    c++;

                var box = collision.AddComponent<BoxCollider2D>();
                box.size = new Vector2((c - start) * Tile, Tile);
                box.offset = (CellCenter(start, r) + CellCenter(c - 1, r)) / 2f;
                box.usedByComposite = true;
            }
        }

        composite.GenerateGeometry();
    }

    private static bool Blocks(int c, int r, bool[,] wallFace) => IsWall(c, r) || wallFace[c, r] || At(c, r) == '~';

    /// <summary>Khung bao các ô đi được, thu vào nửa ô để quái không sinh sát tường.</summary>
    private static Rect WalkableArea(bool[,] wallFace)
    {
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
        for (int r = 0; r < Height; r++)
        {
            for (int c = 0; c < Width; c++)
            {
                if (Blocks(c, r, wallFace))
                    continue;

                Vector2 center = CellCenter(c, r);
                min = Vector2.Min(min, center);
                max = Vector2.Max(max, center);
            }
        }

        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    /// <summary>Khung giới hạn camera bằng cả map; trigger ở layer Ignore Raycast để không chặn di chuyển hay truy vấn kỹ năng.</summary>
    private static PolygonCollider2D CreateCameraBounds(Transform root)
    {
        var bounds = Child(root, "CameraBounds").gameObject;
        bounds.layer = IgnoreRaycastLayer;
        var polygon = bounds.AddComponent<PolygonCollider2D>();
        polygon.isTrigger = true;
        float halfWidth = Width * Tile / 2f, halfHeight = Height * Tile / 2f;
        polygon.SetPath(0, new[]
        {
            new Vector2(-halfWidth, -halfHeight), new Vector2(halfWidth, -halfHeight),
            new Vector2(halfWidth, halfHeight), new Vector2(-halfWidth, halfHeight),
        });
        return polygon;
    }

    private static void ConfineCamera(PolygonCollider2D shape)
    {
        var virtualCamera = Object.FindFirstObjectByType<CinemachineVirtualCamera>();
        if (virtualCamera == null)
        {
            Debug.LogWarning("[BattleMap] No CinemachineVirtualCamera in scene; camera is not confined.");
            return;
        }

        var confiner = virtualCamera.GetComponent<CinemachineConfiner2D>();
        if (confiner == null)
            confiner = virtualCamera.gameObject.AddComponent<CinemachineConfiner2D>();
        confiner.m_BoundingShape2D = shape;
        confiner.InvalidateCache();
        EditorUtility.SetDirty(confiner);
    }

    private static string Pick((string Name, int Weight)[] options, System.Random random)
    {
        int total = 0;
        foreach (var option in options)
            total += option.Weight;

        int roll = random.Next(total);
        foreach (var option in options)
        {
            roll -= option.Weight;
            if (roll < 0)
                return option.Name;
        }

        return options[0].Name;
    }

    private static void SetRect(Object target, string field, Rect value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(field).rectValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
