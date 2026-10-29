# Lõi combat mở rộng + kit 3 hệ — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Thêm kiểu hit (Cone/Line/Dash/Zone/Bounce/Self, hit trễ, tự ngắm), hiệu ứng trạng thái đồng bộ mạng, anim cast theo skill và chỉ số theo hệ. Dùng chúng để tạo kit cho Xạ thủ, Đấu sĩ, Đỡ đòn mà không đổi hành vi skill Hero1.

**Architecture:**
- Hình học và luật hiệu ứng là rules thuần trong asmdef `Gameplay.Combat.Rules` (có test).
- Mỗi kiểu hit là một `ISkillHitShape`, chọn qua registry theo enum trong `SkillDefinition`. Mỗi loại hiệu ứng là một `IStatusEffectHandler`, cũng chọn qua registry.
- `CharacterStatus` (NetworkBehaviour) giữ trạng thái đồng bộ. Các hệ hiện có (vitals, movement, combat, enemy AI) hỏi nó qua vài truy vấn nhỏ.
- Toàn bộ kit là data, do một menu setup sinh ra.

**Tech Stack:** Unity 2022.3.50f1, Photon Fusion 2, NUnit EditMode (`SurvivorJourney.Tests`), MCP for Unity (gọi qua HTTP bằng `scratchpad/mcp.sh`).

**Spec:** `docs/superpowers/specs/2026-10-29-class-combat-kits-design.md`

## Global Constraints

**Hành vi cũ**
- Server quyết mọi dame, hiệu ứng, vị trí dash và vùng; client chỉ gửi input và hiển thị.
- Mọi field mới có mặc định đúng bằng hành vi hiện tại. Asset Hero1_*, `Assets/Resources/Skill 1..4.asset`, `Skill_Slash` không được sửa.
- Pháp sư (`Hero1`, `Hero_Mage`) giữ nguyên skill, chỉ số và hành vi.
- `CharacterSkillCaster`, `PlayerCombat`, `SkillVisualController` chỉ thêm nhánh mới, không viết lại đường cũ.

**Asset**
- VFX lấy từ `Assets/Clone/PhysicsMaterial2D/Resources/prefabs/effects`.
- Anim lấy từ controller của prefab hero.
- Số liệu là placeholder.

**Git**
- Chỉ commit, không push. Commit message một dòng tiêu đề, không body, không Co-Authored-By.
- Chỉ stage file của task.
- Nhiều file trong worktree chỉ khác CRLF so với HEAD (`git diff --ignore-cr-at-eol` rỗng). Trước khi sửa một file như vậy: chạy `git diff --ignore-cr-at-eol --quiet -- <file> && git checkout -- <file>`, để commit chỉ chứa thay đổi thật.
- Không đụng `Assets/Scenes/*.unity`, vì `Multiplayer.unity` có thay đổi thật của người dùng.

**Test và kiểm tra**
- Lệnh test cho mọi task: Unity EditMode qua MCP, `cd scratchpad && ./mcp.sh run_tests '{"mode":"EditMode"}'` rồi `get_test_job` cho tới `succeeded`.
- Trước task 1 là 61 test; sau mỗi task không được có test đỏ.
- Compile: `./mcp.sh refresh_unity '{"mode":"force","scope":"all","compile":"request","wait_for_ready":true}'` rồi `read_console` types `["error"]` phải rỗng.

## Review Focus

1. Mục tiêu chết hoặc despawn giữa lúc Bounce/Zone/hit trễ đang chạy, hoặc người cast chết. Kỳ vọng: bỏ qua mục tiêu đó, không exception, tác vụ của người cast đã chết bị huỷ. Test: `NextBounceTarget_SkipsAlreadyHitAndOutOfRange` (task 1); kiểm `IsDead` / `Object.IsValid` trong mọi shape (task 4).
2. Stun hết hạn giữa lúc quái đang gồng, hoặc player bị stun khi đang channel/aim. Kỳ vọng: quái quay lại AI bình thường; channel kết thúc kèm cooldown, aim bị huỷ không tốn mana (task 3).
3. Khiên lớn hơn dame, dame lớn hơn khiên, giảm dame cộng khiên. Kỳ vọng: không âm, phần dư vào máu. Test: `AbsorbWithShield_*`, `ApplyIncomingDamage_ReductionThenShield` (task 1).
4. Hiệu ứng áp lên Boss/MiniBoss. Kỳ vọng: miễn Stun/Knockback/Pull, Slow × 0.5, Taunt vẫn ăn. Test: `AdjustForTier_*` (task 1).
5. Asset skill cũ (Hero1) sau khi thêm field. Kỳ vọng: `hitShape = Default`, effect rỗng, không anim riêng. Test: `LegacySkills_KeepDefaultBehaviourFields` (task 2).

---

### Task 1: Rules thuần cho hình học và hiệu ứng

**Files:**
- Create: `Assets/Scripts/Gameplay/Combat/Rules/SkillShapeRules.cs`
- Create: `Assets/Scripts/Gameplay/Combat/Rules/StatusEffectType.cs`
- Create: `Assets/Scripts/Gameplay/Combat/Rules/StatusEffectSpec.cs`
- Create: `Assets/Scripts/Gameplay/Combat/Rules/StatusEffectRules.cs`
- Test: `Assets/Tests/Gameplay/SkillShapeRulesTests.cs`
- Test: `Assets/Tests/Gameplay/StatusEffectRulesTests.cs`

**Interfaces:**
- Produces, tất cả trong namespace `Gameplay.Combat`, dùng `UnityEngine.Vector2` (theo `EnemyTargetRules`).
  - Ruling: spec ghi `System.Numerics`, nhưng asmdef này đã dùng UnityEngine.
- `SkillShapeRules`:
  - `static bool IsInCone(Vector2 origin, Vector2 forward, Vector2 point, float radius, float angleDegrees)`
  - `static bool IsInLine(Vector2 origin, Vector2 direction, Vector2 point, float length, float width)`
  - `static int NextBounceTarget(Vector2 from, IReadOnlyList<Vector2> candidates, IReadOnlyList<bool> alreadyHit, float radius)` → index gần nhất, hoặc `-1`.
- `enum StatusEffectType : byte`: `None=0, Slow, Stun, Knockback, Pull, Taunt, Shield, DamageReduction, Heal, DamageOverTime, AttackUp`.
- `[Serializable] struct StatusEffectSpec { public StatusEffectType type; public float magnitude; public float duration; }`.
- `StatusEffectRules`:
  - `static bool IsInstant(StatusEffectType t)`: Knockback, Pull, Heal là tức thì.
  - `static bool AdjustForTier(StatusEffectType t, float magnitude, bool bossTier, out float adjusted)`: `false` = miễn nhiễm.
  - `static void Merge(float curMag, float curRemaining, float newMag, float newDuration, out float mag, out float remaining)`: lấy max của từng giá trị.
  - `static float AbsorbWithShield(float damage, float shield, out float shieldLeft)`: trả về phần dame vào máu.
  - `static float ApplyIncomingDamage(float damage, float reduction, float shield, out float shieldLeft)`.
  - `static float SlowMultiplier(float magnitude)` = `1 - clamp(magnitude, 0, 0.9)`.

- [ ] **Step 1: Viết test**

```csharp
// SkillShapeRulesTests
[Test] public void IsInCone_InsideAngleAndRadius_True() => Assert.That(SkillShapeRules.IsInCone(Vector2.zero, Vector2.right, new Vector2(0.5f, 0.2f), 0.6f, 120f), Is.True);
[Test] public void IsInCone_BehindCaster_False() => Assert.That(SkillShapeRules.IsInCone(Vector2.zero, Vector2.right, new Vector2(-0.3f, 0f), 0.6f, 120f), Is.False);
[Test] public void IsInCone_BeyondRadius_False() => Assert.That(SkillShapeRules.IsInCone(Vector2.zero, Vector2.right, new Vector2(0.7f, 0f), 0.6f, 120f), Is.False);
[Test] public void IsInLine_OnLineWithinWidth_True() => Assert.That(SkillShapeRules.IsInLine(Vector2.zero, Vector2.up, new Vector2(0.1f, 2f), 3f, 0.3f), Is.True);
[Test] public void IsInLine_PastLengthOrBehind_False()
{
    Assert.That(SkillShapeRules.IsInLine(Vector2.zero, Vector2.up, new Vector2(0f, 3.2f), 3f, 0.3f), Is.False);
    Assert.That(SkillShapeRules.IsInLine(Vector2.zero, Vector2.up, new Vector2(0f, -0.2f), 3f, 0.3f), Is.False);
}
[Test] public void NextBounceTarget_SkipsAlreadyHitAndOutOfRange()
{
    var c = new List<Vector2> { new Vector2(0.2f, 0), new Vector2(0.5f, 0), new Vector2(3f, 0) };
    var hit = new List<bool> { true, false, false };
    Assert.That(SkillShapeRules.NextBounceTarget(Vector2.zero, c, hit, 1f), Is.EqualTo(1));
    hit[1] = true;
    Assert.That(SkillShapeRules.NextBounceTarget(Vector2.zero, c, hit, 1f), Is.EqualTo(-1));
}

// StatusEffectRulesTests
[Test] public void AdjustForTier_BossImmuneToStunKnockbackPull()
{
    foreach (var t in new[] { StatusEffectType.Stun, StatusEffectType.Knockback, StatusEffectType.Pull })
        Assert.That(StatusEffectRules.AdjustForTier(t, 1f, true, out _), Is.False);
}
[Test] public void AdjustForTier_BossSlowHalvedTauntKept()
{
    Assert.That(StatusEffectRules.AdjustForTier(StatusEffectType.Slow, 0.4f, true, out float slow), Is.True);
    Assert.That(slow, Is.EqualTo(0.2f).Within(1e-5f));
    Assert.That(StatusEffectRules.AdjustForTier(StatusEffectType.Taunt, 0f, true, out _), Is.True);
}
[Test] public void AdjustForTier_NormalUnchanged()
{
    Assert.That(StatusEffectRules.AdjustForTier(StatusEffectType.Stun, 1f, false, out float m), Is.True);
    Assert.That(m, Is.EqualTo(1f));
}
[Test] public void Merge_KeepsStrongerMagnitudeAndLongerTime()
{
    StatusEffectRules.Merge(0.5f, 0.5f, 0.3f, 2f, out float mag, out float rem);
    Assert.That(mag, Is.EqualTo(0.5f)); Assert.That(rem, Is.EqualTo(2f));
}
[Test] public void AbsorbWithShield_ShieldBiggerThanDamage()
{
    Assert.That(StatusEffectRules.AbsorbWithShield(30f, 50f, out float left), Is.EqualTo(0f));
    Assert.That(left, Is.EqualTo(20f));
}
[Test] public void AbsorbWithShield_DamageBiggerThanShield()
{
    Assert.That(StatusEffectRules.AbsorbWithShield(80f, 50f, out float left), Is.EqualTo(30f));
    Assert.That(left, Is.EqualTo(0f));
}
[Test] public void ApplyIncomingDamage_ReductionThenShield()
{
    Assert.That(StatusEffectRules.ApplyIncomingDamage(100f, 0.3f, 50f, out float left), Is.EqualTo(20f).Within(1e-4f));
    Assert.That(left, Is.EqualTo(0f));
}
[Test] public void SlowMultiplier_ClampsAtNinetyPercent() => Assert.That(StatusEffectRules.SlowMultiplier(2f), Is.EqualTo(0.1f).Within(1e-5f));
```

- [ ] **Step 2: Chạy test.** Expected: compile lỗi / FAIL vì các type chưa có.
- [ ] **Step 3: Implement 4 file theo Interfaces.**
  - Cone: `angle <= angleDegrees / 2` và `distance <= radius`.
  - Line: chiếu điểm lên `direction`; `0 <= t <= length` và khoảng cách vuông góc `<= width / 2`.
- [ ] **Step 4: Chạy test.** Expected: toàn suite xanh (61 + 17 mới).
- [ ] **Step 5: Commit** `feat: rules hinh hoc skill va hieu ung trang thai`

### Task 2: Field mới trong SkillDefinition + test hồi quy asset cũ

**Files:**
- Modify: `Assets/Scripts/Gameplay/SkillDefinition.cs`
- Test: `Assets/Tests/Gameplay/LegacySkillAssetTests.cs`

**Interfaces:**
- Consumes: `StatusEffectSpec` (task 1).
- Produces:
  - `public enum SkillHitShape { Default = 0, Cone, Line, Dash, Zone, Bounce, Self }`, đặt trong `SkillDefinition.cs`.
  - Field private `[SerializeField]`, tên và mặc định đúng như bảng ở mục A của spec, header `"Hit Shape"`, `"Status Effects"`, `"Cast Animation"`.
  - Getter: `HitShape`, `ConeAngle`, `LineLength`, `LineWidth`, `DashDistance`, `DashDuration`, `ZoneDuration`, `ZoneTickInterval`, `BounceCount`, `BounceRadius`, `HitDelay`, `WarningPrefab`, `AutoAimRange`, `TargetEffects` (`IReadOnlyList<StatusEffectSpec>`), `SelfEffects`, `CastAnimationStand`, `CastAnimationMove`, `UsesHitShape => hitShape != SkillHitShape.Default`.
  - `OnValidate`: `Debug.LogWarning` khi `UsesHitShape && (IsProjectile || IsChain)`.

- [ ] **Step 1: Viết test**
  - Test asmdef không tham chiếu được Assembly-CSharp, nên đọc field qua `SerializedObject`.
  - Path: `Assets/GameData/Skills/Hero1_BasicAttack.asset`, `Assets/Resources/Skill 1.asset` … `Skill 4.asset`, `Assets/Skills/Skill_Slash.asset`.

```csharp
[TestCaseSource(nameof(Paths))]
public void LegacySkills_KeepDefaultBehaviourFields(string path)
{
    var so = new UnityEditor.SerializedObject(UnityEditor.AssetDatabase.LoadMainAssetAtPath(path));
    Assert.That(so.FindProperty("hitShape"), Is.Not.Null, "field missing");
    Assert.That(so.FindProperty("hitShape").enumValueIndex, Is.EqualTo(0));
    Assert.That(so.FindProperty("targetEffects").arraySize, Is.EqualTo(0));
    Assert.That(so.FindProperty("selfEffects").arraySize, Is.EqualTo(0));
    Assert.That(so.FindProperty("hitDelay").floatValue, Is.EqualTo(0f));
    Assert.That(so.FindProperty("autoAimRange").floatValue, Is.EqualTo(0f));
    Assert.That(so.FindProperty("castAnimationStand").stringValue, Is.Empty);
}
```

- [ ] **Step 2: Chạy test.** Expected: FAIL "field missing".
- [ ] **Step 3: Thêm field, getter, enum và OnValidate** vào `SkillDefinition.cs`. Không sửa asset nào.
- [ ] **Step 4: Chạy test.** Expected: suite xanh; `git status` không có asset skill cũ nào bị sửa.
- [ ] **Step 5: Commit** `feat: SkillDefinition them kieu hit, hieu ung, anim cast`

### Task 3: CharacterStatus đồng bộ mạng + tích hợp

**Files:**
- Create: `Assets/Scripts/Gameplay/Status/CharacterStatus.cs`
- Create: `Assets/Scripts/Gameplay/Status/IStatusEffectHandler.cs`
- Create: `Assets/Scripts/Gameplay/Status/StatusEffectHandlers.cs`
  - Ruling: file này chứa registry và 10 handler nhỏ (mỗi handler là một class). Tách file sau nếu cần.
- Modify: `Assets/Scripts/Gameplay/CharacterVitals.cs` (`ApplyDamage`)
- Modify: `Assets/Scripts/Network/Photon/PlayerMovement.cs` (`GetCurrentMoveSpeed`, stun)
- Modify: `Assets/Scripts/Network/Photon/PlayerCombat.cs` (`SimulateTick`)
- Modify: `Assets/Scripts/Network/Photon/EnemyController.cs` (`FixedUpdateNetwork`, `FindTarget`, `MoveTowards`)

**Interfaces:**
- Consumes: `StatusEffectType`, `StatusEffectSpec`, `StatusEffectRules` (task 1).
- Produces `Gameplay.CharacterStatus : NetworkBehaviour`:
  - `public const int Capacity = 8;`
  - `[Networked, Capacity(8)] NetworkArray<StatusEntry> _entries`, với `public struct StatusEntry : INetworkStruct { public byte Type; public float Magnitude; public TickTimer Until; public NetworkId Source; }`.
  - `[Networked] public float ShieldRemaining { get; private set; }`.
  - `public bool ServerApply(StatusEffectSpec spec, NetworkObject source, Vector2 hitCenter, float sourceSkillPower)`:
    - chỉ chạy trên StateAuthority;
    - đi qua `AdjustForTier` (bossTier = `EnemyController` có tier Boss/MiniBoss), rồi `Merge`, rồi handler.
  - Truy vấn: `bool IsStunned`, `float MoveSpeedMultiplier`, `float DamageReduction`, `float AttackMultiplier`, `NetworkObject TauntSource`, `bool Has(StatusEffectType)`.
  - `public float ServerAbsorbDamage(float amount)`: giảm dame rồi trừ khiên, dùng `ApplyIncomingDamage`.
  - `public event Action Changed` (client dùng cho VFX ở task 5).
  - `FixedUpdateNetwork` (server): tick DoT qua handler, xoá entry hết hạn. Khi entry Shield hết hạn thì `ShieldRemaining = 0`.
  - `AttackUp`: mọi peer, trong `Render`/`FixedUpdateNetwork`, đồng bộ modifier `Attack` nhân, source `"status"`, từ entry.
- `IStatusEffectHandler { StatusEffectType Type { get; } void OnApply(CharacterStatus s, ref StatusEntry e, StatusEffectSpec spec, Vector2 hitCenter, float sourceSkillPower); void OnTick(CharacterStatus s, ref StatusEntry e, float dt); }`.
- `StatusEffectHandlers.Get(StatusEffectType)`.
- Ý nghĩa `magnitude` theo đúng mục C của spec:
  - Knockback/Pull dời transform root theo hướng ra xa / về `hitCenter`.
  - Heal và Shield lấy % `MaxHealth`.
  - DoT: `magnitude × sourceSkillPower` mỗi giây.

**Tích hợp (mỗi chỗ: không có `CharacterStatus` thì giữ nguyên hành vi cũ):**
- `CharacterVitals.ApplyDamage`: trước khi trừ máu, `amount = status.ServerAbsorbDamage(amount)`.
- `PlayerMovement`:
  - stun → `input = 0`;
  - `GetCurrentMoveSpeed` nhân `status.MoveSpeedMultiplier`.
- `PlayerCombat.SimulateTick`: stun xử lý như nhánh `!gameplayAllowed || isDead`, tức kết thúc cast/channel và huỷ aim.
- `EnemyController.FixedUpdateNetwork`:
  - stun → `SetState(Idle)` và `_stateTimer = TickTimer.None`, return;
  - `MoveTowards` nhân `MoveSpeedMultiplier`;
  - `FindTarget`: `TauntSource` còn sống và hostile → trả vitals của nó.

- [ ] **Step 1:** Trước khi sửa, khôi phục EOL cho các file Modify (xem Global Constraints).
- [ ] **Step 2:** Implement `CharacterStatus`, handler và các tích hợp.
- [ ] **Step 3: Compile + chạy suite.** Expected: 0 lỗi compile, suite xanh.
- [ ] **Step 4: Kiểm Editor** qua `execute_code`:
  - add `CharacterStatus` vào một bản instantiate của `Player.prefab`, chưa spawn;
  - xác nhận `IsStunned == false`, `MoveSpeedMultiplier == 1`, `DamageReduction == 0` khi chưa có runner.
  - Expected: chạy không exception, giá trị mặc định đúng.
- [ ] **Step 5: Commit** `feat: CharacterStatus hieu ung trang thai dong bo mang`

### Task 4: Kiểu hit mới, dash, tự ngắm, áp hiệu ứng khi trúng

**Files:**
- Create: `Assets/Scripts/Gameplay/Combat/Shapes/ISkillHitShape.cs` (gồm `SkillCastContext`)
- Create: `Assets/Scripts/Gameplay/Combat/Shapes/ConeShape.cs`, `LineShape.cs`, `DashShape.cs`, `ZoneShape.cs`, `BounceShape.cs`, `SelfShape.cs`
- Create: `Assets/Scripts/Gameplay/Combat/Shapes/SkillHitShapes.cs` (registry)
- Modify: `Assets/Scripts/Gameplay/CharacterSkillCaster.cs`
- Modify: `Assets/Scripts/Network/Photon/PlayerCombat.cs` (`TryCastAuthoritative` routing, auto-aim)
- Modify: `Assets/Scripts/Network/Photon/PlayerMovement.cs` (dash)

**Interfaces:**
- Consumes:
  - `SkillDefinition.HitShape` và các getter mới (task 2);
  - `CharacterStatus.ServerApply` (task 3);
  - `SkillShapeRules` (task 1).
- Produces:
  - `sealed class SkillCastContext`: Caster `CharacterSkillCaster`, Skill, LevelMultiplier, Aim (normalized), Origin (orbit pivot), HitCenter, CasterObject `NetworkObject`.
  - `interface ISkillHitShape`:
    - `SkillHitShape Shape { get; }`
    - `bool Begin(SkillCastContext ctx)`: hit ngay, hoặc tạo tác vụ kéo dài.
    - `bool Tick(SkillCastContext ctx, float dt)`: `true` = xong.
  - `SkillHitShapes.Get(SkillHitShape)`.
  - `CharacterSkillCaster` thêm:
    - `public bool TryCastShapeAuthoritative(SkillDefinition skill, int level, Vector2 aim)`: mana, `selfEffects`, `hitDelay` qua tác vụ chờ, gọi `Begin`.
    - `internal void HitTargets(SkillCastContext ctx, List<CharacterVitals> targets)`: dame qua `CalculateDamage`, rồi `targetEffects` qua `CharacterStatus` của mục tiêu.
    - Giữ danh sách `List<(ISkillHitShape, SkillCastContext)> _running`; `TickProjectilesAuthoritative` tick nó.
    - `OnDisable`, hoặc khi `vitals.IsDead`, xoá `_running`.
  - `PlayerMovement`:
    - `[Networked] TickTimer DashTimer`, `[Networked] Vector2 DashVelocity`;
    - `public void ServerStartDash(Vector2 direction, float distance, float duration)`;
    - `public bool IsDashing`.
    - Lúc dash: `delta = DashVelocity * dt` qua `MoveWithCollisions`, bỏ input. Stun thì đặt `DashTimer = None`.
- Hành vi từng shape (tham số từ task 2):
  - **Cone:** dùng `IsInCone`, origin = pivot, forward = aim (hoặc facing).
  - **Line:** dùng `IsInLine`, xuyên hết.
  - **Dash:** `ServerStartDash(aim, dashDistance, dashDuration)`; mỗi tick hit bán kính `hitRadius` quanh body; HashSet chống trúng lặp.
  - **Zone:** tâm = `HitCenter` (ground target nếu `targetRange > 0`, ngược lại vị trí người cast); mỗi `zoneTickInterval` hit `AllInRadius` trong `zoneDuration`.
  - **Bounce:** mục tiêu đầu = preferred/closest trong `hitRadius`, sau đó `NextBounceTarget` tối đa `bounceCount` lần, cách nhau 0.1s.
  - **Self:** không mục tiêu, chỉ `selfEffects`.
- Mọi shape bỏ qua mục tiêu `IsDead` hoặc `!Object.IsValid`.
- Đường cũ (`TryCastAuthoritative`, `Detonate`, `HitAlongPath`) cũng áp `targetEffects` lên mục tiêu trúng và `selfEffects` khi cast thành công, **chỉ khi list không rỗng**. Skill cũ có list rỗng nên không đổi. Cần cho `Tank_Push` và `Fighter_RingSlash` (dùng `AllInRadius` cũ).
- `PlayerCombat.TryCastAuthoritative(slot)`:
  - `skill.UsesHitShape` → `TryCastShapeAuthoritative`;
  - ngược lại giữ nguyên 3 nhánh cũ.
- Auto-aim: nếu `skill.AutoAimRange > 0` và lần cast không có aim chủ động (input `Aim` = 0 ở tick này), aim = hướng tới preferred target, hoặc quái gần nhất trong tầm (`SkillTargetResolver.ResolveClosest` quanh pivot). Không có thì dùng `_aimDirection`. Projectile cũ dùng aim này.

- [ ] **Step 1:** Khôi phục EOL các file Modify.
- [ ] **Step 2:** Implement shapes, registry, caster, routing, dash và auto-aim.
- [ ] **Step 3: Compile + suite.** Expected: 0 lỗi, suite xanh, test hồi quy task 2 vẫn xanh.
- [ ] **Step 4: Kiểm Editor** qua `execute_code`:
  - với mỗi giá trị `SkillHitShape` khác Default, `SkillHitShapes.Get(x) != null` và `.Shape == x`.
  - Expected: 6/6.
- [ ] **Step 5: Commit** `feat: kieu hit Cone Line Dash Zone Bounce Self va tu ngam`

### Task 5: Hiển thị — zone, cảnh báo, anim cast riêng, VFX trạng thái

**Files:**
- Modify: `Assets/Scripts/Gameplay/SkillVisualController.cs` (`Play`)
- Modify: `Assets/Scripts/Gameplay/PlayerAnimationController.cs` (`PlayAnimation`, `BeginSkillPresentation`, `PlaySkillVisualOnly`)
- Create: `Assets/Scripts/Gameplay/Status/StatusEffectVisualCatalog.cs` (ScriptableObject, `[Serializable] Entry { StatusEffectType type; GameObject prefab; }`, `GameObject Get(StatusEffectType)`)
- Create: `Assets/Scripts/Gameplay/Status/CharacterStatusView.cs` (MonoBehaviour client: nghe `CharacterStatus.Changed`, bật/tắt instance prefab, gắn con vào root nhân vật)

**Interfaces:**
- Consumes: getter task 2, `CharacterStatus` task 3.
- Hành vi:
  - `SkillVisualController.Play`:
    - nếu `UsesHitShape && HitShape == Zone && IsGroundTargeted` → `PlayGroundTarget`, thời gian `= max(VisualDuration, ZoneDuration)`;
    - nếu `HitDelay > 0 && WarningPrefab != null` → hiện warning tại cùng điểm trong `HitDelay`, sau đó mới phát visual chính (dùng hàng đợi giống `PendingChain`).
    - Các shape khác đi đường mặc định hiện có.
  - `PlayerAnimationController`:
    - lưu `_presentedSkill` trong `BeginSkillPresentation(skill)`;
    - `PlayAnimation(stateId)` với state skill: nếu `_presentedSkill.CastAnimationStand/Move` khác rỗng và `animator.HasState(0, hash)` → crossfade state đó, ngược lại dùng binding cũ;
    - `PlaySkillVisualOnly(skill)`: nếu skill có `CastAnimationStand` hợp lệ → crossfade 1 lần lên body (đánh thường Xạ thủ/Đấu sĩ).
  - `CharacterStatusView` không chạy trên dedicated server (`DedicatedServerLaunchOptions.IsDedicatedServerProcess`).

- [ ] **Step 1:** Khôi phục EOL các file Modify.
- [ ] **Step 2:** Implement.
- [ ] **Step 3: Compile + suite.** Expected: xanh.
- [ ] **Step 4: Commit** `feat: hien thi zone, canh bao, anim cast rieng, VFX trang thai`

### Task 6: Chỉ số theo hệ

**Files:**
- Modify: `Assets/Scripts/Gameplay/Data/HeroDefinition.cs`
- Modify: `Assets/Scripts/Network/Photon/PlayerCombat.cs` (`Spawned`)

**Interfaces:**
- Produces:
  - `[Serializable] public struct ClassStatModifier { public CharacterStatId stat; public float multiplier; }`;
  - `HeroDefinition.ClassStatModifiers` (`IReadOnlyList`, mặc định rỗng).
- `PlayerCombat.Spawned` (mọi peer):
  - `characterStats.RemoveModifiersFromSource("hero-class")`;
  - với mỗi entry `multiplier != 1`: `AddModifier(stat, multiplier, StatModifierOperation.Multiplicative, "hero-class")`;
  - xong thì `characterVitals` cập nhật max (dùng API reset/refresh max có sẵn nếu có; nếu không, `ResetResources()` trên server ngay sau spawn).

- [ ] **Step 1:** Khôi phục EOL, implement.
- [ ] **Step 2: Compile + suite.** Expected: xanh.
- [ ] **Step 3: Kiểm Editor:** `Hero1` và `Hero_Mage` có `ClassStatModifiers.Count == 0`. Expected: đúng.
- [ ] **Step 4: Commit** `feat: chi so theo he trong HeroDefinition`

### Task 7: Tool Setup Class Kits — sinh 15 skill, catalog, component

**Files:**
- Modify: `Assets/Editor/GameplayVerticalSliceSetup.cs` (menu mới `Tools/Gameplay/Setup Class Kits`, public static `SetupClassKits()`)
- Generated (commit):
  - `Assets/GameData/Skills/Marksman/*.asset`, `Fighter/*.asset`, `Tank/*.asset`;
  - `Assets/GameData/Status/StatusEffectVisualCatalog.asset`;
  - `Hero_Marksman/Fighter/Tank.asset`;
  - `Assets/Prefabs/Player.prefab`;
  - 22 prefab quái trong `EnemySpecs()`.

**Interfaces:**
- Consumes: mọi field/component từ task 2–6.
- **Quy tắc tạo:**
  - Asset chưa có thì tạo; có rồi thì **không ghi đè** (giống `SetupClassHero`).
  - `targetLayers` copy từ `Assets/Resources/Skill 2.asset`.
  - Skill aim dạng line/hướng: `aimable=1`, `releaseToCast=1`, `aimIndicatorPrefab` copy từ `Skill 2`.
  - Skill chọn điểm: `targetRange`, `aimIndicatorPrefab`, `rangeIndicatorPrefab` copy từ `Skill 4`.
  - `warningPrefab = com_RangeAim_3x3`.
- **Số liệu (placeholder):**
  - Ruling: spec ghi khoảng cách 1.5–6, nhưng world nhỏ (Hero1 dùng `targetRange` 0.9, `hitRadius` 0.35–1.25). Mọi khoảng cách thu về tỉ lệ này. Cái giá nếu sai: chỉnh số trong asset.
  - **Đánh thường:** `useAttackSpeedAsCooldown=1`, `damageSource=AttackPower`, `manaCost=0`, `playsCastAnimation=0`.
  - **Skill S1–Ult:** `manaCost` 20/25/30/50, `cooldown` 4/7/9/20, `baseDamage` 30/35/40/90.
- **Kit (VFX ở `…/prefabs/effects/<Tên>.prefab`; ô "—" là không có hiệu ứng):**

**Xạ thủ:**

| Asset | VFX | Thiết lập | Hiệu ứng | Anim cast |
|---|---|---|---|---|
| `Marksman_FireArrow` | Hunt_FireArrow | projectileSpeed 5, range 2.5, maxTargets 1, autoAimRange 2, hitRadius 0.15 | — | `HeroShootAttackStand/Move` |
| `Marksman_FrostSnipe` | Hunt_FrostSnipe | Line, length 2.5, width 0.3, aim | Slow 0.4 / 2s | `HeroShootAttackStand/Move` |
| `Marksman_FrostTrap` | Hunt_FrostTrap | Zone, targetRange 1, hitRadius 0.35, zoneDuration 5, tick 0.5 | Slow 0.5 / 1s | `HeroShootAttackStand/Move` |
| `Marksman_ElecFall` | Hunt_ElecFall | Zone, targetRange 1, hitRadius 0.45, zoneDuration 3, tick 0.3 | — | `HeroShootAttackStand/Move` |
| `Marksman_FireSnipe` | Hunt_FireSnipe | Line, length 3.5, width 0.35, hitDelay 0.3 | Knockback 0.3 | `HeroShootAttackStand/Move` |

**Đấu sĩ:**

| Asset | VFX | Thiết lập | Hiệu ứng | Anim cast |
|---|---|---|---|---|
| `Fighter_BasicSlash` | Samuri_BasicSlash | Cone 120°, hitRadius 0.4 | — | `Skill_Attack1` |
| `Fighter_DashSlash` | Samuri_DashSlash | Dash 0.8 / 0.2s, hitRadius 0.25, aim | — | `Skill_Attack1` |
| `Fighter_RingSlash` | Samuri_RingSlash_4x4 | Default AllInRadius, hitRadius 0.5, anchor CharacterRoot | — | `Skill_Attack1` |
| `Fighter_StunSlash` | Samuri_StunSlash | Cone 100°, hitRadius 0.5 | Stun 1s | `Skill_Attack1` |
| `Fighter_MutiSlash` | Samuri_MutiSlash | Default chain 6, spacing 0, interval 0.15, chainStartRadius 0, hitRadius 0.5 | — | `Skill_Attack1` |

**Đỡ đòn** (anim mặc định):

| Asset | VFX | Thiết lập | Hiệu ứng |
|---|---|---|---|
| `Tank_Slash` | Swdm_slash | Cone 110°, hitRadius 0.38, attackPowerMultiplier 0.8 | — |
| `Tank_Charge` | Swdm_charge | Dash 1.0 / 0.25s, hitRadius 0.25, aim | Stun 0.8s |
| `Tank_ShieldStart` | Swdm_ShieldStart | Self | self: Shield 0.25 / 4s, DamageReduction 0.3 / 4s |
| `Tank_Push` | Kit_Push | Default AllInRadius, hitRadius 0.5 | Taunt 3s, Knockback 0.3 |
| `Tank_Gravity` | Kit_Gravity | Default AllInRadius, ground targetRange 1, hitRadius 0.6, hitDelay 0.5 | Pull 0.5, Taunt 3s |

  - Ruling: `Tank_Gravity` cần `UsesHitShape` để có `hitDelay`, nên dùng `Zone` với `zoneDuration` = 1 tick.
- **Hero:**
  - Gán basic + 4 skill vào `Hero_Marksman`, `Hero_Fighter`, `Hero_Tank` (chỉ khi slot còn trỏ skill của Hero1, tức chưa chỉnh tay).
  - `classStatModifiers` (chỉ khi rỗng) theo bảng mục E của spec.
- **Catalog:** theo bảng mục C của spec.
- **Component:**
  - `Player.prefab`: thêm `CharacterStatus` + `CharacterStatusView` (catalog) vào root.
  - Mỗi prefab quái trong `EnemySpecs()`: thêm cả hai qua `PrefabUtility.LoadPrefabContents`/`SaveAsPrefabAsset`, giống `MakeNetworked`.

- [ ] **Step 1:** Khôi phục EOL `Player.prefab` và implement menu.
- [ ] **Step 2:** Compile, chạy menu `Tools/Gameplay/Setup Class Kits`, rồi chạy lại lần 2.
  - Expected: lần 2 không đổi file nào (`git status` giống sau lần 1).
- [ ] **Step 3: Kiểm Editor** qua `execute_code`:
  - 3 hero đủ 5 slot, slot không null, VFX không null;
  - `castAnimationStand` (nếu có) tồn tại trong controller của variant tương ứng;
  - `Hero1`/`Hero_Mage` vẫn trỏ skill cũ;
  - Player.prefab và 22 quái có `CharacterStatus`;
  - catalog có 8 entry không null.
  - Expected: tất cả đúng.
- [ ] **Step 4: Chạy suite.** Expected: xanh.
- [ ] **Step 5: Kiểm hình thô.** Mở preview VFX bằng `SkillVisualPreview` (hoặc instantiate prefab VFX trong scene tạm, không lưu) và chụp `manage_camera screenshot` 3 skill tiêu biểu (Line, Cone, Zone). Ghi các VFX bị lệch hướng/scale vào báo cáo cuối, không sửa số.
- [ ] **Step 6: Commit** `feat: tool Setup Class Kits va kit Xa thu, Dau si, Do don`
