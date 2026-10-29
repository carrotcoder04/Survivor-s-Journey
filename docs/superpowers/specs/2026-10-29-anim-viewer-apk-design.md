# Anim Viewer APK — Design

Ngày: 2026-10-29

## Mục tiêu

App Android riêng (APK) để xem anim của các prefab nhân vật, quái, mini boss, boss trên điện thoại, không cần server hay Editor.

Thành công khi:
- Cài APK lên máy, mở app, chọn được tab và prefab.
- Bấm nút anim nào thì clip đó play, chỉnh được loop và tốc độ.
- Zoom và kéo được để xem kỹ.

## Phạm vi

- Nguồn prefab: toàn bộ `.prefab` trong `Assets/Clone/PhysicsMaterial2D/Resources/prefabs/avatar/` (khoảng 300 cái, đều có Animator).
- Mỗi thư mục con là một tab: `hero`, `boss`, `miniboss`, `w1`…`w9`, `npc`, `ghost`. Prefab nằm thẳng trong `avatar/` vào tab "Khác".
- Màn hình ngang (landscape).
- Ngoài phạm vi:
  - Gameplay, damage, VFX của skill.
  - Lật trái/phải, ô tìm kiếm.
  - Prefab ngoài thư mục `avatar/`.

## Thành phần

### 1. `AnimViewerCatalog` (ScriptableObject, runtime)
- Lưu danh sách `Category { string name; string[] resourcePaths; }`.
- `resourcePaths` là đường dẫn tương đối với `Resources/`, không có đuôi, ví dụ `prefabs/avatar/boss/FireSlimeBoss`.
- Asset nằm ở `Assets/AnimViewer/AnimViewerCatalog.asset` và được scene tham chiếu trực tiếp, không đặt trong Resources.

### 2. `AnimViewerCatalogBuilder` (Editor)
- Quét thư mục `avatar/` và ghi lại catalog.
- Tab sắp theo thứ tự: Hero, Boss, MiniBoss, W1…W9, NPC, Ghost, Khác. Prefab trong mỗi tab sắp theo tên.
- Chạy bằng menu `Tools/Anim Viewer/Rebuild Catalog`, và tự chạy trước khi build.

### 3. `AnimViewerStage` (runtime)
- Load một prefab bằng `Resources.Load<GameObject>(path)`.
- Instantiate dưới một holder đang inactive, xoá mọi `MonoBehaviour` trên instance, rồi mới bật holder lên. Giữ lại Animator, Renderer, SortingGroup vì chúng không phải MonoBehaviour.
- Lấy danh sách clip từ `animator.runtimeAnimatorController.animationClips`, lọc trùng theo tên.
- Play clip bằng `PlayableGraph` + `AnimationPlayableOutput` + `AnimationClipPlayable`:
  - Tốc độ: `SetSpeed`.
  - Loop tắt: dừng ở frame cuối khi `time >= clip.length`.
  - Loop bật: quấn time về đầu (wrap).
- Khi đổi prefab: huỷ graph, huỷ instance, gọi `Resources.UnloadUnusedAssets()`.
- Camera tự căn theo bounds của renderer.
- Prefab không có Animator hoặc không có clip: hiện "Không có anim", không lỗi.

### 4. `AnimViewerUI` (runtime, uGUI + TextMeshPro)
Tạo UI bằng code trong `Awake` để scene gọn và không phải nối dây bằng tay:
- **Trên cùng:** thanh tab cuộn ngang. Tab đang chọn được tô sáng.
- **Dưới tab:** nút Prev, `TMP_Dropdown` liệt kê prefab của tab, nút Next. Prev/Next chạy vòng trong tab. Hiện số thứ tự dạng "12/28".
- **Giữa:** vùng xem prefab, tên prefab ở trên.
- **Cột phải:** ScrollView chứa một nút cho mỗi clip, ghi tên và độ dài (vd "attack 0.83s"). Clip đang play được tô sáng.
- **Dưới cùng:** toggle Loop (mặc định bật), các nút tốc độ 0.25x / 0.5x / 1x / 2x (mặc định 1x), nút Reset view.

### 5. `AnimViewerCameraControl` (runtime)
- Zoom 2 ngón (pinch) và kéo 1 ngón để pan camera orthographic.
- Trong Editor dùng chuột: con lăn để zoom, kéo chuột trái để pan.
- Bỏ qua thao tác chạm khi ngón tay đang nằm trên UI.

### 6. Scene `Assets/AnimViewer/AnimViewer.unity`
- Gồm Camera orthographic, EventSystem, một object chứa các component trên và tham chiếu catalog.

### 7. `AnimViewerBuild` (Editor)
Menu `Build/Build Anim Viewer (Android APK)`. Lệnh này:
1. Dựng lại catalog.
2. Lưu lại `productName`, Android `applicationIdentifier` và `defaultInterfaceOrientation` hiện tại.
3. Đặt `productName = "Anim Viewer"`, id `com.survivorsjourney.animviewer`, orientation `LandscapeLeft`.
4. Gọi `BuildPipeline.BuildPlayer` với duy nhất scene AnimViewer, target Android, output `Builds/AnimViewer.apk`.
5. Trả lại các setting cũ trong `finally`.

Nếu chưa cài Android Build Support thì báo lỗi rõ ràng và dừng.

## Rủi ro

- **APK nặng:** Unity luôn đóng gói toàn bộ mọi thư mục `Resources` trong project, kể cả effect. Chấp nhận.
- **Script trong prefab có `Awake` phụ thuộc thứ khác:** đã tránh bằng cách xoá script khi holder còn inactive, nên `Awake` không bao giờ chạy.
- **Animator Override Controller:** `animationClips` vẫn trả về các clip đã override, không cần xử lý riêng.

## Kiểm tra

- Play scene AnimViewer trong Editor:
  - Duyệt qua mỗi tab vài prefab, play vài clip.
  - Thử loop, tốc độ, zoom, pan.
  - Console không có lỗi.
- Build APK, cài lên máy thật và kiểm tra lại các bước trên bằng cảm ứng.
