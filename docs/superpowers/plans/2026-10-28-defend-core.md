# Chế độ giữ trụ — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Trận co-op 20 đợt có trụ ở giữa; quái ra từ N cửa (N = số người), đánh trụ; trụ vỡ = thua; người chết hồi sau 5s; click quái để xem máu + ưu tiên đánh.

**Architecture:** Luật thuần (chọn mục tiêu quái, cửa ra quái, ưu tiên đòn thường) nằm trong assembly `Gameplay.Combat.Rules` và có EditMode test. Phần mạng (Fusion, server-authoritative) sửa `EnemyController`, `MatchDirector`, `CharacterSkillCaster`, input. Asset/scene do editor tool `GameplayVerticalSliceSetup` tạo.

**Tech Stack:** Unity 2022.3.50f1, Photon Fusion 2, NUnit (Unity Test Framework), C#.

**Spec:** `docs/superpowers/specs/2026-10-28-defend-core-design.md`

## Global Constraints

- Server-authoritative: mọi thay đổi HP/vị trí/thắng thua chỉ chạy trên state authority (`Object.HasStateAuthority` / `Runner.IsServer`), như code hiện có.
- Số TEMP: trụ MaxHealth 3000, Defense 5; `respawnSeconds` 5; `gateDistance` 3.0; `gateSpread` 0.3; `aggroRadius` mặc định 1.0; hồi sinh với `reviveHealthFraction` (0.5).
- Mỗi cửa đang mở sinh **đủ** danh sách quái của đợt (kể cả boss/mini boss, mỗi cửa 1 con). Số cửa = số người lúc bắt đầu đợt 1, kẹp 1..4, cố định cả trận.
- UI chọn quái chỉ hiện cho người chọn (không đồng bộ mạng); chỉ `NetworkId Target` đi qua input.
- Commit chỉ add đúng file của task — working tree đang có file sửa dở không liên quan (`Item_0001.asset`, `ShopCatalog.asset`, `Home.unity`): **không add**.
- Unity Editor đang mở project → không chạy batchmode. Kiểm compile: đọc `%LOCALAPPDATA%\Unity\Editor\Editor.log` (tìm `error CS`) sau khi Unity recompile; chạy test: Unity Test Runner (EditMode) — qua unityMCP nếu kết nối được, không thì nhờ người dùng bấm Run và báo kết quả.

## Review Focus

1. Người chơi rời trận giữa chừng: cửa đã mở giữ nguyên (không re-roll), timer hồi sinh của người rời không làm lỗi (`PlayerProgression` bị despawn → bỏ qua).
2. Quái đang đánh người chơi, người chơi chết → quái quay lại trụ ngay tick sau (không đứng đánh xác).
3. Click trúng quái đang trong animation chết (`IsAlive == false`) → không chọn.
4. Quái đang chọn bị despawn (`Runner.TryFindObject` thất bại) → server rơi về `ResolveClosest`, client tự bỏ chọn — không NullReference.
5. Trụ chết đúng tick quái cuối đợt 20 chết → phải ra đúng một kết quả (Defeat kiểm trước Victory trong cùng tick).

---

### Task 1: Luật thuần + test

**Files:**
- Create: `Assets/Scripts/Gameplay/Combat/Rules/EnemyTargetRules.cs`
- Create: `Assets/Scripts/Gameplay/Combat/Rules/SpawnGateRules.cs`
- Create: `Assets/Scripts/Gameplay/Combat/Rules/AttackTargetRules.cs`
- Test: `Assets/Tests/Gameplay/DefendCoreRulesTests.cs`

**Interfaces:**
- Produces (namespace `Gameplay.Combat`):
  - `EnemyTargetRules.CoreTarget = -1`, `EnemyTargetRules.NoTarget = -2`
  - `int EnemyTargetRules.ChooseTarget(Vector2 enemy, Vector2 core, bool coreAlive, IReadOnlyList<Vector2> livingPlayers, float aggroRadius)` → index người chơi gần nhất trong bán kính (≤ aggroRadius), hoặc `CoreTarget`, hoặc `NoTarget`.
  - `enum SpawnGate : byte { North = 0, East = 1, South = 2, West = 3 }`
  - `int SpawnGateRules.PickGates(int playerCount, System.Random random)` → bitmask (bit i = gate i), số bit = `Clamp(playerCount, 1, 4)`, chọn không lặp.
  - `int SpawnGateRules.CountGates(int mask)`; `void SpawnGateRules.GetGates(int mask, List<SpawnGate> results)` (thứ tự N,E,S,W).
  - `Vector2 SpawnGateRules.GetGatePosition(SpawnGate gate, Vector2 center, float distance)` → N=(0,+d), E=(+d,0), S=(0,-d), W=(-d,0) cộng center.
  - `bool AttackTargetRules.CanUseSelected(bool exists, bool alive, bool hostile, float sqrDistance, float hitRadius)` → true khi cả 3 cờ true và `sqrDistance <= hitRadius²`.

- [ ] **Step 1: Viết test** — `DefendCoreRulesTests` (namespace `SurvivorJourney.Tests.Gameplay`, style như `ProgressionRulesTests`):
  - `ChooseTarget_PlayerInsideAggro_ReturnsClosestPlayer`: enemy (0,0), players [(0.9,0),(0.5,0)], radius 1 → `1`.
  - `ChooseTarget_PlayerOutsideAggro_ReturnsCore`: players [(1.5,0)], coreAlive → `CoreTarget`.
  - `ChooseTarget_NoPlayersCoreDead_ReturnsNoTarget` → `NoTarget`.
  - `ChooseTarget_CoreDeadPlayerFar_ReturnsNoTarget`: players [(5,0)], coreAlive false → `NoTarget`.
  - `PickGates_ReturnsOneGatePerPlayer` (TestCase 1,2,3,4): `CountGates == n` với `new System.Random(seed)` cho seed 0..49.
  - `PickGates_ClampsToRange`: 0 → 1 cửa, 7 → 4 cửa (mask `0b1111`).
  - `PickGates_EveryGateCanBeChosen`: 1 người, seed 0..199 → hợp mask = `0b1111`.
  - `GetGatePosition_FourDirections`: center (1,1), d 3 → N (1,4), E (4,1), S (1,-2), W (-2,1).
  - `CanUseSelected_InRange_True` (sqr 0.04, radius 0.3); `_OutOfRange_False` (sqr 0.25, radius 0.3); `_Dead_False`; `_Missing_False`; `_Friendly_False`.
- [ ] **Step 2: Chạy test → FAIL** (lỗi compile: type chưa tồn tại). Test Runner EditMode, filter `DefendCoreRulesTests`.
- [ ] **Step 3: Viết 3 file luật** theo đúng chữ ký trên (static class, không phụ thuộc MonoBehaviour).
- [ ] **Step 4: Chạy test → PASS**, toàn bộ EditMode cũ vẫn PASS.
- [ ] **Step 5: Commit** `feat: luật mục tiêu quái, cửa ra quái, ưu tiên đòn thường` (add 3 file luật + test + `.meta`).

---

### Task 2: Data + trụ `DefenseCore`

**Files:**
- Modify: `Assets/Scripts/Gameplay/Data/EnemyDefinition.cs` — thêm `[SerializeField, Min(0f)] float aggroRadius = 1f;` + `public float AggroRadius`.
- Modify: `Assets/Scripts/Gameplay/Data/MatchConfig.cs` — header `"Defend core"`: `respawnSeconds = 5f` (Min 0), `gateDistance = 3f` (Min 0.5), `gateSpread = 0.3f` (Min 0); getter `RespawnSeconds`, `GateDistance`, `GateSpread`. Field `reviveDeadPlayersBetweenWaves` giữ nguyên (không còn dùng, thêm tooltip "Không dùng trong chế độ giữ trụ").
- Create: `Assets/Scripts/Network/Photon/DefenseCore.cs`

**Interfaces:**
- Produces: `DefenseCore : NetworkBehaviour` với `public static DefenseCore Current { get; }` (gán trong `Spawned`, về null trong `Despawned` nếu là chính nó), `public CharacterVitals Vitals`, `public Vector2 Position => transform.position`, `public float Radius` (serialized, mặc định 0.35), `public bool IsAlive => Vitals != null && !Vitals.IsDead`. `[RequireComponent(typeof(CharacterVitals))]`.
- Produces: `EnemyDefinition.AggroRadius`, `MatchConfig.RespawnSeconds/GateDistance/GateSpread`.

- [ ] **Step 1:** Thêm field/getter vào `EnemyDefinition`, `MatchConfig`.
- [ ] **Step 2:** Viết `DefenseCore` (không logic khác ngoài đăng ký `Current` và expose vitals).
- [ ] **Step 3:** Kiểm compile qua `Editor.log`: không có `error CS`.
- [ ] **Step 4: Commit** `feat: DefenseCore + config giữ trụ`.

---

### Task 3: Quái nhắm trụ — `EnemyController`

**Files:**
- Modify: `Assets/Scripts/Network/Photon/EnemyController.cs` (`FixedUpdateNetwork` ~108-175, `ResolveStrike` ~197, `FindClosestLivingPlayer` ~236)

**Interfaces:**
- Consumes: `EnemyTargetRules.ChooseTarget`, `DefenseCore.Current`, `EnemyDefinition.AggroRadius`.

- [ ] **Step 1:** Thay `FindClosestLivingPlayer(out Vector2 toTarget)` bằng `CharacterVitals FindTarget(EnemyDefinition definition, out Vector2 toTarget, out float targetRadius)`: gom vị trí người chơi sống & thù địch (như vòng lặp cũ) vào list tái sử dụng (field, không alloc mỗi tick), gọi `ChooseTarget`; `CoreTarget` → `DefenseCore.Current.Vitals`, `targetRadius = core.Radius`; người chơi → `targetRadius = 0`.
- [ ] **Step 2:** Tầm đánh trong `FixedUpdateNetwork` và `ResolveStrike` = `AttackRange + BodyRadius + targetRadius`. `ResolveStrike` nhận thêm `targetRadius`.
- [ ] **Step 3:** Mục tiêu được chọn lại mỗi tick (đảm bảo Review Focus #2: người chết → tick sau về trụ). `NoTarget` → Idle, không di chuyển.
- [ ] **Step 4:** Compile sạch (`Editor.log`). Test Task 1 vẫn PASS.
- [ ] **Step 5: Commit** `feat: quái ưu tiên đánh trụ, đánh người khi lại gần`.

---

### Task 4: `MatchDirector` — cửa, thua khi trụ vỡ, hồi sinh

**Files:**
- Modify: `Assets/Scripts/Network/Photon/MatchDirector.cs` (`FixedUpdateNetwork` ~148-185, `StartWave` ~201, `BuildSpawnQueue` ~226, `SpawnEnemy` ~270, `PickSpawnPosition` ~306, `CompleteWave` ~327, `ReviveDeadPlayers` ~569)
- Modify: `Assets/Scripts/Network/Photon/PlayerProgression.cs` — `[Networked] public TickTimer RespawnTimer { get; set; }` (server ghi).
- Modify: `Assets/Scripts/Network/Photon/PlayerController.cs` — `public void ServerTeleport(Vector2 position)`: đặt `Body.position` và gọi `NetworkTransform.Teleport(position)` của root (nếu có).

**Interfaces:**
- Consumes: `SpawnGateRules.*`, `DefenseCore.Current`, `MatchConfig.RespawnSeconds/GateDistance/GateSpread`.
- Produces: `[Networked] public int ActiveGates { get; private set; }` (bitmask) trên `MatchDirector`; `PlayerProgression.RespawnTimer`.

- [ ] **Step 1: Cửa.** Trong `StartWave(1)` (chỉ khi `ActiveGates == 0`): đếm người chơi trong `PlayerProgression.All`, `ActiveGates = SpawnGateRules.PickGates(count, _random)`. Log `[MATCH] Gates: N,E…`.
- [ ] **Step 2: Sinh quái theo cửa.** Hàng đợi spawn chứa cặp `(catalogIndex, SpawnGate)`: `BuildSpawnQueue` nhân danh sách của đợt cho từng cửa trong `ActiveGates` (xen kẽ cửa để các cửa ra đều). `PickSpawnPosition(SpawnGate)` = `GetGatePosition(gate, core.Position, GateDistance)` + offset ngẫu nhiên trong hình tròn `GateSpread`. Không có `DefenseCore.Current` → giữ code cũ (vòng quanh người chơi, mỗi entry 1 lần).
- [ ] **Step 3: Thua.** Đầu nhánh trận đang chạy của `FixedUpdateNetwork`: `if (DefenseCore.Current != null && !DefenseCore.Current.IsAlive) { FinishMatch(Defeat); return; }` — đặt **trước** mọi đường tới Victory (Review Focus #5). `AreAllPlayersDead()` → Defeat chỉ khi `DefenseCore.Current == null`.
- [ ] **Step 4: Hồi sinh.** Mỗi tick khi có trụ, với mỗi `PlayerProgression` còn tồn tại: chết & `RespawnTimer` chưa chạy → `RespawnTimer = TickTimer.CreateFromSeconds(Runner, config.RespawnSeconds)`; timer hết hạn → `Controller.ServerTeleport(core.Position + random hướng * (core.Radius + 0.3f))`, `Vitals.TryRevive(config.ReviveHealthFraction)`, `RespawnTimer = TickTimer.None`. Gọi `ReviveDeadPlayers()` giữa đợt chỉ khi không có trụ.
- [ ] **Step 5: `BossId`.** Grep cả repo: nếu chỉ `GameplayHudController` dùng → để lại cho Task 6 xoá cùng HUD; không đổi ở đây.
- [ ] **Step 6:** Compile sạch, test EditMode PASS.
- [ ] **Step 7: Commit** `feat: cửa ra quái theo số người, thua khi trụ vỡ, hồi sinh 5s`.

---

### Task 5: Chọn quái + ưu tiên đòn thường

**Files:**
- Create: `Assets/Scripts/Gameplay/TargetSelection.cs` (namespace `Gameplay`, MonoBehaviour, chỉ chạy client local)
- Modify: `Assets/Scripts/Network/Photon/NetworkPlayerController.cs:24-30` — `NetworkPlayerInput` thêm `public NetworkId Target;`
- Modify: `Assets/Scripts/Network/Photon/FusionInputCollector.cs` — khi build input gán `input.Target = TargetSelection.SelectedId`.
- Modify: `Assets/Scripts/Gameplay/CharacterSkillCaster.cs` (`ResolveTargets` ~335) — thêm `public CharacterVitals PreferredTarget { get; set; }`.
- Modify: `Assets/Scripts/Network/Photon/PlayerCombat.cs` — trên server khi đọc input: `Runner.TryFindObject(input.Target, out var obj)` → `caster.PreferredTarget = obj ? obj.GetComponent<CharacterVitals>() : null`.

**Interfaces:**
- Consumes: `AttackTargetRules.CanUseSelected`, `EnemyController.IsAlive`, `EnemyController.Vitals`.
- Produces: `TargetSelection.SelectedId` (`static NetworkId`), `TargetSelection.Selected` (`static EnemyController`, null nếu không chọn). Có `[SerializeField] SpriteRenderer marker` (vòng dưới chân, có thể null).

- [ ] **Step 1: `TargetSelection.Update`:** `Input.GetMouseButtonDown(0)` hoặc touch `Began` → nếu `EventSystem.current.IsPointerOverGameObject(pointerId)` thì bỏ qua; ngược lại `Physics2D.OverlapPoint(worldPoint)` (dùng `Camera.main`) → `GetComponentInParent<EnemyController>()` còn `IsAlive` → chọn; không trúng → bỏ chọn. Mỗi frame: `Selected` null/`!IsAlive`/không còn `Object` → bỏ chọn (Review Focus #3, #4). Marker bám vị trí `Selected`, ẩn khi không chọn.
- [ ] **Step 2:** Input + `PlayerCombat` gán `PreferredTarget` như Files.
- [ ] **Step 3:** `ResolveTargets` nhánh đơn mục tiêu: nếu `PreferredTarget` qua `CanUseSelected(exists, !IsDead, IsHostile(vitals, preferred), sqrDistance từ center tới collider.ClosestPoint, skill.HitRadius)` → dùng nó, không thì `ResolveClosest` như cũ. `HasTargetInRange` cũng chấp nhận `PreferredTarget` theo cùng luật. Nhánh `AllInRadius` không đổi.
- [ ] **Step 4:** Compile sạch, test PASS.
- [ ] **Step 5: Commit** `feat: click chọn quái, đòn thường ưu tiên quái đang chọn`.

---

### Task 6: HUD — khung mục tiêu góc trên phải + đếm ngược hồi sinh

**Files:**
- Modify: `Assets/Scripts/UI/GameplayHudController.cs` (khối Boss ~31-34, `UpdateBoss` ~109-126)
- Modify: `Assets/Scripts/Network/Photon/MatchDirector.cs` — xoá `BossId` nếu sau sửa HUD không còn ai dùng.

**Interfaces:**
- Consumes: `TargetSelection.Selected`, `PlayerProgression.RespawnTimer`.

- [ ] **Step 1:** Đổi tên field `bossRoot/bossNameText/bossHealthFill` → `targetRoot/targetNameText/targetHealthFill` với `[FormerlySerializedAs]` để giữ reference trong scene. `UpdateBoss` → `UpdateTarget()`: hiện khi `TargetSelection.Selected` sống; text = tiền tố theo tier (`Boss`→"BOSS: ", `MiniBoss`→"MINI BOSS: ", `Elite`→"TINH ANH: ", `Normal`→"") + `DisplayName`; fill = `Vitals.HealthRatio`.
- [ ] **Step 2:** Đếm ngược hồi sinh: nếu HUD đã có một `Text` phù hợp để hiện thông báo (ví dụ text trạng thái đợt) thì khi người chơi local chết và `RespawnTimer` đang chạy, hiện `"Hồi sinh sau {Mathf.CeilToInt(remaining)}s"`; không có chỗ sẵn → bỏ bước này, ghi chú lại trong báo cáo.
- [ ] **Step 3:** Grep `BossId`; xoá nếu không còn dùng.
- [ ] **Step 4:** Compile sạch.
- [ ] **Step 5: Commit** `feat: khung máu mục tiêu góc trên phải, bỏ HUD boss tự động`.

---

### Task 7: Setup tool — quái từng đợt, trụ, scene, HUD

**Files:**
- Modify: `Assets/Editor/GameplayVerticalSliceSetup.cs` (`SetupEnemies` ~316, `SetupMatchConfig` ~430, `BuildWavePlan` ~484, `SetupMultiplayerScene` ~593, `BuildHud` ~650)

**Interfaces:**
- Consumes: `DefenseCore`, `TargetSelection`, `MatchConfig` fields mới, `PlayerHeadBarView` (field `vitals` serialized).

- [ ] **Step 1: Quái mới.** Thêm `EnemySpec` (giá trị TEMP, tăng dần: Health ×~1.25/đợt bắt đầu từ Slime 30; Attack, Experience tăng tương ứng; Elite ×2.5 máu, `DropTable = "Normal"`). Key + prefab theo bảng spec mục E:
  `FlyingGoblin`(w1/FlyingGoblin_Green), `Yeti`(w2/Yeti_Blue), `Battery`(w2/Battery_Blue), `SmallDemon`(w3/SmallDemon_Red), `FatDemon`(w3/FatDemon_Green), `Lizard`(w4/Lizard_Red), `Stud`(w4/Stud_Black), `CthulhuThugs`(w5/CthulhuThugs_Black), `Aliens`(w6/Aliens_Green), Elite: `EliteTreant`(w8/TreantSwordsman_Red), `EliteMonk`(w5/MonkAssassin_Purple), `EliteDefender`(w7/Defender_Red), `EliteZombie`(w9/ZombieMuscleMan). Gọi `ReportAnimatorStates` cho từng prefab mới; thiếu `Run`/`Normal_Attack1` → `Report` "ERROR".
- [ ] **Step 2: Bảng đợt.** `BuildWavePlan` mới: đợt thường 1 loại quái theo bảng spec (đợt 1-3: Slime, GoblinShield, SlimeSorcerer), số lượng `4 + wave` (TEMP); đợt 5/10/15/20 = boss/mini boss có sẵn ×1 + quái đợt trước ×6. Multiplier giữ công thức cũ.
- [ ] **Step 3: Menu.** `[MenuItem("Tools/Gameplay/Setup Defend Core Mode")]` chạy `Run(forceWavePlan: true)`; menu cũ gọi `Run(forceWavePlan: false)`. `SetupMatchConfig` ghi đè `waves` khi `forceWavePlan`.
- [ ] **Step 4: Trụ trong scene.** `SetupMultiplayerScene`: tìm/ tạo root `DefenseCore` ở (0,0): `NetworkObject` (SortKey kế tiếp như MatchDirector), `CharacterStats` với profile `GameData/Stats/DefenseCore.asset` (tạo bằng `WriteStatProfile`-style: MaxHealth 3000, Defense 5), `CharacterVitals` (team Players, `regenerateMana` false), `DefenseCore`, `CircleCollider2D` (radius 0.35) trên layer mà `SkillTargetResolver`/enemy dùng cho người chơi, `SpriteRenderer` hình tạm (sprite có sẵn trong project, scale ~0.7), thanh máu: instance head bar của Player (nếu tách được) gán `vitals` = vitals trụ; không thì Report "WARN core hp bar".
- [ ] **Step 5: TargetSelection.** Thêm GameObject `TargetSelection` (component + marker SpriteRenderer vòng tròn, sortingOrder thấp hơn quái) vào scene.
- [ ] **Step 6: HUD.** `BuildHud`: khối target dùng lại GameObject boss cũ, anchor/pivot góc trên phải (`(1,1)`), offset `(-20,-20)`, rộng ~320.
- [ ] **Step 7: Chạy menu** `Tools/Gameplay/Setup Defend Core Mode`, rồi `Tools/Gameplay/Validate Match Config` → Console: 0 vấn đề, Report không có `ERROR`.
- [ ] **Step 8: Commit** `feat: setup tool cho chế độ giữ trụ (quái từng đợt, trụ, HUD)` — add `.cs` tool + asset mới trong `GameData/Enemies`, `GameData/Stats`, `MatchConfig_CoopRun.asset`, prefab quái đã thêm component, `Multiplayer.unity`. Không add `Home.unity`/shop/item.

---

### Task 8: Play test

- [ ] Host 1 người trong `Multiplayer.unity`: trụ có thanh máu ở (0,0); quái chỉ ra từ 1 cửa; đi về trụ.
- [ ] Đứng gần quái (< aggroRadius) → quái quay sang đánh mình; chạy xa → quay về trụ.
- [ ] Chết → sau 5s hồi cạnh trụ với 50% máu.
- [ ] Click quái → khung góc trên phải hiện tên/máu, vòng dưới chân; click chỗ trống → ẩn; quái chết → ẩn. Bấm nút skill không làm mất chọn.
- [ ] Đứng giữa 2 quái, chọn con xa hơn (vẫn trong tầm) → đòn thường trúng con đã chọn.
- [ ] Bật `unlockAllSkills`/đứng yên cho trụ vỡ → màn Defeat.
- [ ] (Nếu có 2 client) 2 người → 2 cửa, gấp đôi quái.
- [ ] Ghi kết quả từng mục; lỗi → `superpowers:systematic-debugging`.
