# Anim Viewer APK Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build một APK Android riêng ("Anim Viewer"). App duyệt khoảng 300 prefab trong `Resources/prefabs/avatar/` theo tab và play thử từng AnimationClip.

**Architecture:**
- Logic thuần (phân tab, wrap index, thời gian clip) nằm trong một asmdef không phụ thuộc engine nên test được bằng EditMode.
- Runtime gồm 4 MonoBehaviour: Catalog, Stage, CameraControl, UI. UI dựng bằng code.
- Editor có 2 phần: builder catalog và lệnh build. Lệnh build tạo scene bằng code, tạm đổi PlayerSettings rồi trả lại.

**Tech Stack:** Unity 2022.3.50f1, uGUI + TextMeshPro 3.0.7, Playables (`UnityEngine.Animations`), legacy Input Manager (`activeInputHandler: 0`), NUnit EditMode.

**Spec:** `docs/superpowers/specs/2026-10-29-anim-viewer-apk-design.md`

## Global Constraints

- Nguồn prefab: `Assets/Clone/PhysicsMaterial2D/Resources/prefabs/avatar/` (đệ quy 1 cấp thư mục con).
- Thứ tự tab: Hero, Boss, MiniBoss, W1…W9, NPC, Ghost, Khác. Prefab sắp theo tên (ordinal, không phân biệt hoa thường).
- Tên app `Anim Viewer`, id `com.survivorsjourney.animviewer`, orientation `LandscapeLeft`, output `Builds/AnimViewer.apk`.
- Loop mặc định bật. Tốc độ: 0.25 / 0.5 / 1 / 2, mặc định 1.
- Build xong phải trả lại `productName`, Android `applicationIdentifier`, `defaultInterfaceOrientation` trong `finally`.
- Commit: 1 dòng tiêu đề, không body, không Co-Authored-By. KHÔNG push.

## Review Focus

- **Prefab không có Animator hoặc controller rỗng:** hiện "Không có anim", không exception. Test `ClipNames_NullOrEmpty_ReturnsEmpty`, Task 1.
- **Controller có nhiều state dùng chung một clip:** mỗi tên clip chỉ ra một nút. Test `DistinctClipNames_RemovesDuplicatesKeepsOrder`, Task 1.
- **Clip dài 0s, hoặc loop tắt mà time vượt length:** time kẹp ở `length`, không chia cho 0. Test `ClipTime_*`, Task 1.
- **Tab rỗng (không có prefab):** không tạo tab. Prev/Next trên list 1 phần tử vẫn ở index 0. Test `WrapIndex_*` và `BuildCategories_SkipsEmpty`, Task 1.
- **Prefab có script `Awake` phụ thuộc network/singleton:** không được chạy `Awake`. Kiểm bằng tay ở Task 3: console sạch khi duyệt tab `boss` và `hero`.

---

### Task 1: Rules thuần + test

**Files:**
- Create: `Assets/AnimViewer/Rules/AnimViewer.Rules.asmdef` (name `AnimViewer.Rules`, `noEngineReferences: true`, `autoReferenced: true`)
- Create: `Assets/AnimViewer/Rules/AnimViewerRules.cs` (namespace `AnimViewer.Rules`)
- Modify: `Assets/Tests/SurvivorJourney.Tests.asmdef`: thêm GUID của asmdef mới vào `references`.
- Test: `Assets/Tests/AnimViewer/AnimViewerRulesTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class CategoryEntry { public string Name; public List<string> Paths; }`
  - `static string CategoryKeyFor(string relativeToAvatar)`: `"boss/X.prefab"` → `"boss"`, `"X.prefab"` → `""`.
  - `static string DisplayName(string key)`: `hero`→`Hero`, `boss`→`Boss`, `miniboss`→`MiniBoss`, `w1`→`W1`, `npc`→`NPC`, `ghost`→`Ghost`, `""`→`Khác`, key lạ → viết hoa chữ đầu.
  - `static List<CategoryEntry> BuildCategories(IEnumerable<string> relativePrefabPaths, string resourcesPrefix)`:
    - `resourcesPrefix` = `"prefabs/avatar"`.
    - Path ra không có `.prefab`, ví dụ `prefabs/avatar/boss/FireSlimeBoss`.
    - Tab sắp theo thứ tự trong Global Constraints, tab key lạ xếp trước `Khác` theo tên.
  - `static int WrapIndex(int index, int count)`: count ≤ 0 → 0.
  - `static float ClipTime(float time, float length, bool loop)`: length ≤ 0 → 0; loop → `time % length`; không loop → `min(time, length)`.
  - `static List<string> DistinctClipNames(IEnumerable<string> names)`: null → rỗng; bỏ null/rỗng; giữ thứ tự xuất hiện đầu tiên.

- [ ] **Step 1: Viết test.** Tạo `AnimViewerRulesTests` trong namespace `SurvivorJourney.Tests.AnimViewer`, các assert:
  - `CategoryKeyFor_Subfolder` = `"boss"`; `CategoryKeyFor_Root` = `""`.
  - `DisplayName_KnownKeys`: `miniboss` → `"MiniBoss"`, `w3` → `"W3"`, `""` → `"Khác"`.
  - `BuildCategories_OrdersTabsAndSortsPrefabs`:
    - Input `{"w2/b.prefab","boss/Z.prefab","boss/a.prefab","hero/h.prefab","x.prefab"}`.
    - Tên tab ra đúng thứ tự `["Hero","Boss","W2","Khác"]`.
    - Paths của Boss = `["prefabs/avatar/boss/a","prefabs/avatar/boss/Z"]`.
  - `BuildCategories_SkipsEmpty`: input rỗng → list rỗng.
  - `WrapIndex_Wraps`: `(-1,5)`→4, `(5,5)`→0. `WrapIndex_SingleOrEmpty`: `(1,1)`→0, `(3,0)`→0.
  - `ClipTime_Loop`: `(2.5,1,true)`→0.5. `ClipTime_NoLoopClamps`: `(2.5,1,false)`→1. `ClipTime_ZeroLength`: `(3,0,true)`→0.
  - `ClipNames_NullOrEmpty_ReturnsEmpty`: null → Count 0.
  - `DistinctClipNames_RemovesDuplicatesKeepsOrder`: `{"idle","run","idle","",null,"atk"}` → `["idle","run","atk"]`.
- [ ] **Step 2: Tạo asmdef + `AnimViewerRules` rỗng (signature trả mặc định), thêm reference vào test asmdef.** Chờ Unity compile; `Editor.log` không có `error CS`.
- [ ] **Step 3: Chạy test để thấy FAIL.** Dùng MCP `run_tests` (EditMode, filter `AnimViewerRulesTests`). Không có MCP thì nhờ người dùng mở Test Runner. Kỳ vọng: các test FAIL.
- [ ] **Step 4: Implement `AnimViewerRules`.**
- [ ] **Step 5: Chạy lại. Kỳ vọng: tất cả PASS.**
- [ ] **Step 6: Commit** `feat: AnimViewer rules + test`

### Task 2: Catalog + builder

**Files:**
- Create: `Assets/AnimViewer/Scripts/AnimViewerCatalog.cs` (namespace `AnimViewer`)
- Create: `Assets/AnimViewer/Editor/AnimViewerCatalogBuilder.cs` (namespace `AnimViewer.EditorTools`)

**Interfaces:**
- Consumes: `AnimViewerRules.BuildCategories`, `CategoryEntry`
- Produces:
  - `AnimViewerCatalog : ScriptableObject` với `[Serializable] class Category { public string name; public string[] resourcePaths; }` và `public IReadOnlyList<Category> Categories`.
  - `AnimViewerCatalogBuilder`:
    - `public const string CatalogPath = "Assets/AnimViewer/AnimViewerCatalog.asset"`.
    - `public static AnimViewerCatalog Rebuild()`: tạo asset nếu chưa có, ghi đè danh sách, `SetDirty` + `SaveAssets`, log tổng số tab và prefab.
    - Menu `Tools/Anim Viewer/Rebuild Catalog`.
  - Quét bằng `AssetDatabase.FindAssets("t:Prefab", new[]{AvatarRoot})`, chỉ giữ prefab nằm thẳng trong `avatar/` hoặc trong thư mục con cấp 1.

- [ ] **Step 1: Implement 2 file.**
- [ ] **Step 2: Chạy menu `Tools/Anim Viewer/Rebuild Catalog`.** Dùng MCP `execute_menu_item`, hoặc nhờ người dùng chạy.
  - Kỳ vọng log: 15 tab, khoảng 300 prefab (hero 60, boss 22, miniboss 19…).
  - Mở `.asset` kiểm vài path dạng `prefabs/avatar/boss/FireSlimeBoss`.
- [ ] **Step 3: Commit** `feat: AnimViewer catalog`

### Task 3: Stage (load, strip script, play clip)

**Files:**
- Create: `Assets/AnimViewer/Scripts/AnimViewerStage.cs`

**Interfaces:**
- Consumes: `AnimViewerRules.ClipTime`, `AnimViewerRules.DistinctClipNames`
- Produces (class `AnimViewerStage : MonoBehaviour`):
  - `bool Show(string resourcePath)`: false nếu load null.
  - `IReadOnlyList<AnimationClip> Clips`
  - `int CurrentClip`
  - `void PlayClip(int index)`
  - `bool Loop { get; set; }`
  - `float Speed { get; set; }`
  - `Bounds ContentBounds`
  - `event Action ContentChanged`
  - `event Action ClipChanged`

Cách làm:
- **Load:** `Resources.Load<GameObject>`, Instantiate dưới holder đang inactive, `DestroyImmediate` mọi `MonoBehaviour` trong instance (`GetComponentsInChildren<MonoBehaviour>(true)`), rồi mới bật holder.
- **Clip:** lấy `Animator` đầu tiên có `runtimeAnimatorController != null`; danh sách clip = `animationClips` lọc trùng theo tên.
- **Play:** `PlayableGraph` + `AnimationPlayableOutput.Create(graph,"viewer",animator)` + `AnimationClipPlayable`.
  - `graph.SetTimeUpdateMode(DirectorUpdateMode.Manual)`.
  - Mỗi `Update`: tăng thời gian theo `Time.deltaTime*Speed`, `playable.SetTime(ClipTime(...))`, `graph.Evaluate()`.
- **Đổi prefab:** `graph.Destroy()`, `Destroy(instance)`, `Resources.UnloadUnusedAssets()`.
- **Bounds:** gộp `Renderer.bounds` của mọi renderer; không có renderer thì lấy bounds 1×1 tại gốc.
- **Mặc định:** clip đầu tiên tự play sau khi `Show`.

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Kiểm tạm.** Tạo scene trống, gắn Stage, gọi `Show("prefabs/avatar/boss/FireSlimeBoss")` từ `Start` (code tạm, không commit).
  - Kỳ vọng: boss hiện ra và play clip đầu, console không lỗi.
  - Lặp lại với một prefab `hero`. Xoá code tạm.
- [ ] **Step 3: Commit** `feat: AnimViewer stage play clip bang Playables`

### Task 4: Camera control

**Files:**
- Create: `Assets/AnimViewer/Scripts/AnimViewerCameraControl.cs`

**Interfaces:**
- Produces (class `AnimViewerCameraControl : MonoBehaviour`, cần `Camera` orthographic):
  - `void Frame(Bounds b)`: tâm camera vào `b.center`; `orthographicSize = max(b.extents.y, b.extents.x / aspect) * 1.3f`; lưu lại làm mức "reset".
  - `void ResetView()`
  - Thao tác:
    - Pinch 2 ngón đổi size, kẹp trong [0.1×, 5×] size reset.
    - Kéo 1 ngón để pan theo world delta.
    - Editor: con lăn để zoom, giữ chuột trái để kéo.
    - Bỏ qua nếu `EventSystem.current.IsPointerOverGameObject(fingerId)` lúc bắt đầu chạm.

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Commit** `feat: AnimViewer camera zoom pan`

### Task 5: UI

**Files:**
- Create: `Assets/AnimViewer/Scripts/AnimViewerUI.cs`

**Interfaces:**
- Consumes:
  - `AnimViewerCatalog.Categories`
  - `AnimViewerStage` (Show, Clips, PlayClip, CurrentClip, Loop, Speed, ContentBounds, ContentChanged, ClipChanged)
  - `AnimViewerCameraControl` (Frame, ResetView)
  - `AnimViewerRules.WrapIndex`
- Produces: `AnimViewerUI : MonoBehaviour` với `[SerializeField] AnimViewerCatalog catalog; AnimViewerStage stage; AnimViewerCameraControl cameraControl;`. Dựng toàn bộ Canvas trong `Awake`.

Layout:
- `Canvas` ScreenSpaceOverlay, `CanvasScaler` ScaleWithScreenSize 1920×1080, match 0.5.
- **Trên cùng (cao 90):** ScrollRect ngang chứa nút tab. Tab chọn có nền sáng.
- **Hàng 2 (cao 80):** `[◀ Prev]` `TMP_Dropdown` (rộng 600) `[Next ▶]` và label `"12/28"`.
- **Giữa:** label tên prefab cỡ 40, căn giữa trên vùng xem.
- **Cột phải (rộng 420):** ScrollRect dọc, mỗi clip một nút `"{clip.name}  {clip.length:0.00}s"`. Nút đang play được tô sáng. Không có clip thì hiện label `"Không có anim"`.
- **Dưới cùng (cao 80):** Toggle `Loop` (bật), các nút `0.25x 0.5x 1x 2x` (1x sáng), nút `Reset view`.
- **Font:** dùng `TMP_Settings.defaultFontAsset`. Chữ "Khác" và "Không có anim" cần glyph tiếng Việt: dùng font fallback có sẵn `LiberationSans SDF - Fallback`. Nếu thiếu glyph thì đổi thành "Khac" / "Khong co anim".
- **Luồng:**
  - Chọn tab → đổ lại dropdown → `ShowIndex(0)`.
  - Prev/Next → `ShowIndex(WrapIndex(i±1,n))`.
  - `ShowIndex` → `stage.Show` → `cameraControl.Frame(stage.ContentBounds)` → dựng lại nút clip.
- **Lúc mở app:** tab đầu, prefab đầu.

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Commit** `feat: AnimViewer UI`

### Task 6: Scene + build APK

**Files:**
- Create: `Assets/AnimViewer/Editor/AnimViewerBuild.cs`
- Create (do code sinh ra): `Assets/AnimViewer/AnimViewer.unity`

**Interfaces:**
- Consumes: `AnimViewerCatalogBuilder.Rebuild()`, các component Task 3–5.
- Produces:
  - `public const string ScenePath = "Assets/AnimViewer/AnimViewer.unity"`.
  - `public static void CreateScene(AnimViewerCatalog catalog)`:
    - `EditorSceneManager.NewScene(EmptyScene)`.
    - Camera orthographic tag `MainCamera`, nền `#383838`, gắn `AnimViewerCameraControl`.
    - `EventSystem` + `StandaloneInputModule`.
    - GameObject `AnimViewer` có `AnimViewerStage` + `AnimViewerUI`, gán 3 field bằng `SerializedObject`.
    - Save vào `ScenePath`.
  - Menu `Tools/Anim Viewer/Create Scene`: Rebuild catalog rồi `CreateScene`.
  - Menu `Build/Build Anim Viewer (Android APK)`:
    1. Nếu `!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android)` thì `Debug.LogError` và return.
    2. Hỏi lưu scene đang mở (`SaveCurrentModifiedScenesIfUserWantsTo`).
    3. Rebuild catalog, `CreateScene`.
    4. Lưu các setting rồi set giá trị theo Global Constraints.
    5. `BuildPlayer` với `scenes = {ScenePath}`, `target = Android`, `locationPathName = "Builds/AnimViewer.apk"`, `EditorUserBuildSettings.buildAppBundle = false` (lưu/trả lại luôn giá trị này).
    6. Trả lại setting trong `finally`. Log kết quả và dung lượng file (MB).

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Chạy `Tools/Anim Viewer/Create Scene`, Play scene trong Editor.**
  - Kỳ vọng:
    - 15 tab.
    - Đổi tab, Prev/Next, dropdown đều chạy.
    - Bấm nút clip thì đổi anim.
    - Loop tắt thì dừng ở frame cuối.
    - 0.25x thấy chậm rõ.
    - Con lăn zoom, kéo chuột pan, Reset view về như cũ.
    - Console không lỗi khi duyệt hết tab `boss` và `hero`.
- [ ] **Step 3: Commit** `feat: AnimViewer scene + lenh build APK`
- [ ] **Step 4: Chạy `Build/Build Anim Viewer (Android APK)`.**
  - Kỳ vọng: có file `Builds/AnimViewer.apk`, log ra dung lượng.
  - `ProjectSettings/ProjectSettings.asset` không đổi so với trước khi build (`git diff --stat ProjectSettings` rỗng).
- [ ] **Step 5: Giao APK.**
  - ≤ 50MB: gửi qua Telegram.
  - > 50MB: hỏi người dùng cắm USB để `adb install`, hoặc tự copy file.
