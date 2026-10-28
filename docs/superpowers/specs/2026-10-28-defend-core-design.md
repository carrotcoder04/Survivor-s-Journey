# Chế độ giữ trụ (20 đợt)

Ngày: 2026-10-28 · Nhánh: `Nam-Gameplay`

## Mục tiêu

Trận co-op 20 đợt giữ nguyên khung hiện có (`MatchDirector`, `MatchConfig`, `WavePlanRules`), thêm một **trụ**
ở giữa map. Quái đi đánh trụ; người chơi đánh quái để bảo vệ trụ. Trụ vỡ = thua. Qua hết đợt 20 = thắng.

**Thành công khi:** vào trận thấy trụ có thanh máu ở (0,0); quái sinh quanh trụ và đi về phía trụ; người chơi
đứng gần thì quái quay sang đánh người; trụ hết máu → màn Defeat; người chơi chết → 5 giây sau hồi sinh cạnh
trụ; mỗi đợt thường là một loại quái khác nhau; qua đợt 20 → Victory.

## Giữ nguyên

- 20 đợt, đợt 5/15 mini boss, 10/20 boss (`WavePlanRules`), Elite ở đợt 16–19.
- EXP đội, lên cấp, điểm skill, rơi đồ/rương/vàng/mảnh, màn kết quả.

## A. Trụ — `DefenseCore` (mới, `Assets/Scripts/Network/Photon/DefenseCore.cs`)

- `NetworkBehaviour` trên một scene NetworkObject đặt ở (0,0) trong `Multiplayer.unity`.
- Dùng `CharacterVitals` (team `Players`) + `CharacterStats` với profile `GameData/Stats/DefenseCore.asset`
  (TEMP: MaxHealth 3000, Defense 5, không hồi mana). Cùng team người chơi → skill người chơi không trúng trụ.
- Không di chuyển: chỉ `NetworkObject`, không `NetworkTransform`.
- Hình tạm: sprite vuông/tròn đơn giản + `CircleCollider2D` (để skill/target resolver nhận diện) + thanh máu
  (dùng lại `PlayerHeadBarView` nếu gắn được vào `CharacterVitals` không phải player; nếu không thì một
  `SpriteRenderer` scale theo `HealthRatio`).
- `public static DefenseCore Current` (đăng ký trong `Spawned`, xoá trong `Despawned`) để quái và director tìm.

## B. Quái chọn mục tiêu — `EnemyController`

- `EnemyDefinition` thêm `aggroRadius` (float, mặc định 1.0).
- Luật thuần (test được), đặt trong `Gameplay.Combat.Rules` hoặc `Gameplay.Progression`:
  `EnemyTargetRules.ChooseTarget(enemyPos, corePos, coreAlive, players[], aggroRadius)`:
  1. Có người chơi sống trong `aggroRadius` → người gần nhất.
  2. Ngược lại, trụ còn sống → trụ.
  3. Ngược lại → không có mục tiêu (đứng yên).
- `FindClosestLivingPlayer` được thay bằng hàm dùng luật trên, trả về `CharacterVitals`. Tầm đánh tới trụ
  cộng thêm bán kính trụ (`DefenseCore.Radius`) để quái không phải chạm tâm trụ.
- Sát thương lên trụ dùng nguyên `CombatDamageCalculator.CalculateBasicAttack`.

## C. Thắng / thua — `MatchDirector`

- Mỗi tick (đang trong trận): `DefenseCore.Current != null && DefenseCore.Current.Vitals.IsDead` → `FinishMatch(Defeat)`.
- Có trụ → **bỏ** `AreAllPlayersDead()` → Defeat. Scene không có trụ → giữ luật cũ (cả đội chết = thua).
- Victory sau đợt 20: giữ nguyên.
- `PickSpawnPosition`: tâm sinh quái = vị trí trụ (thay vì trung bình người chơi). Không có trụ → giữ cách cũ.

## D. Hồi sinh — `MatchDirector` + `MatchConfig`

- `MatchConfig` thêm `respawnSeconds` (mặc định 5). Bỏ `reviveDeadPlayersBetweenWaves` khỏi luồng chạy
  (giữ field để không vỡ asset, không dùng nữa).
- Server giữ `Dictionary<PlayerRef, TickTimer>`: thấy người chơi chết mà chưa có timer → tạo timer;
  hết giờ → dịch người chơi tới cạnh trụ (offset nhỏ ngẫu nhiên, qua API di chuyển của `PlayerMovement`/
  `NetworkTransform` hiện có) rồi `Vitals.TryRevive(reviveHealthFraction)`.
- HUD: nếu `GameplayHudController` có chỗ hiện text thì hiện "Hồi sinh sau Xs" cho người chơi đang chết
  (đọc từ `[Networked]` thời gian hồi sinh trên `PlayerProgression`). Không có chỗ sẵn → bỏ qua phần HUD.

## E. Quái từng đợt — `Editor/GameplayVerticalSliceSetup.cs`

- Thêm `EnemySpec` cho các loại quái mới (giá trị TEMP, tăng dần theo đợt), prefab từ `avatar/w*`.
- Bảng đợt mới (quái đi kèm boss = loại quái của đợt trước):

| Đợt | Quái | Đợt | Quái |
|---|---|---|---|
| 1 | Slime_Green (có sẵn) | 11 | w4/Lizard_Red |
| 2 | GoblinShields_Blue (có sẵn) | 12 | w4/Stud_Black |
| 3 | SlimeSorcerer_Blue (có sẵn) | 13 | w5/CthulhuThugs_Black |
| 4 | w1/FlyingGoblin_Green | 14 | w6/Aliens_Green |
| 5 | MiniBossLizard + quái đợt 4 | 15 | MiniBossGiant + quái đợt 14 |
| 6 | w2/Yeti_Blue | 16 | Elite w8/TreantSwordsman_Red |
| 7 | w2/Battery_Blue | 17 | Elite w5/MonkAssassin_Purple |
| 8 | w3/SmallDemon_Red | 18 | Elite w7/Defender_Red |
| 9 | w3/FatDemon_Green | 19 | Elite w9/ZombieMuscleMan |
| 10 | BossWorld1 + quái đợt 9 | 20 | BossFireSlime + quái đợt 19 |

- Prefab thiếu state anim `Run`/`Normal_Attack1` (kiểm qua `ReportAnimatorStates`) → ghi vào Report để thay.
- Menu mới `Tools/Gameplay/Setup Defend Core Mode`: chạy setup như cũ nhưng **ghi đè** bảng đợt
  (menu cũ vẫn chỉ tạo bảng khi chưa có), tạo `DefenseCore` trong scene, gán profile stat.
- `EnemyTier.Elite` cho đợt 16–19 để `MatchConfig.Validate` vẫn qua.

## F. Kiểm thử

- EditMode test (`Assets/Tests`): `EnemyTargetRules` — người trong bán kính / ngoài bán kính / trụ chết /
  nhiều người chọn gần nhất.
- `MatchConfig.Validate` chạy qua menu `Validate Match Config` sau khi setup: 0 lỗi.
- Play test scene Multiplayer (host 1 người): trụ có máu, quái đi về trụ, đứng gần bị quái đánh, chết hồi
  sau 5s, để trụ vỡ → Defeat.

## Ngoài phạm vi

Nhiều phó bản/map, vé vào, giới hạn lượt, thưởng riêng của phó bản, art trụ thật.
