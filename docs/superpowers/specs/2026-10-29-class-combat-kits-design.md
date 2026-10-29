# Lõi combat mở rộng + kit Xạ thủ / Đấu sĩ / Đỡ đòn — Design

> Ngày: 2026-10-29 · Branch: `Nam-Gameplay` · Đã duyệt qua Telegram (phần 1 lõi combat, phần 2 kit).

## Mục tiêu

- Thêm kiểu hit, hiệu ứng trạng thái, anim cast theo skill và chỉ số theo hệ vào hệ skill hiện có, để 3 hệ mới có lối chơi riêng.
- Kit mới cho **Xạ thủ, Đấu sĩ, Đỡ đòn**.
- **Pháp sư giữ nguyên bộ skill Hero1 hiện tại**, không đổi skill, chỉ số hay hành vi.
- Code dễ sửa và dễ mở rộng:
  - mỗi kiểu hit là một class riêng;
  - mỗi loại hiệu ứng có một handler riêng;
  - skill là data trong Inspector;
  - phần tính toán là rules thuần, có unit test.

## Ràng buộc

- **Server quyết mọi thứ.** Server tính dame, hiệu ứng, vị trí dash và vùng; client chỉ gửi input và hiển thị.
- **Không đổi hành vi cũ.**
  - Mọi field mới có giá trị mặc định đúng bằng hành vi hiện tại.
  - Asset skill cũ (Hero1_*, Skill 1, Skill_Slash) không phải sửa.
  - Đường code cũ (`ClosestSingle` / `AllInRadius` / projectile / chain / channel / ground target / aim) giữ nguyên.
- **Chỉ thêm code, không viết lại.** `CharacterSkillCaster`, `PlayerCombat`, `SkillVisualController` chỉ thêm nhánh mới.
- **Asset có sẵn.**
  - VFX từ `Assets/Clone/PhysicsMaterial2D/Resources/prefabs/effects`.
  - Anim từ controller của prefab hero.
- **Số liệu là placeholder**, chỉnh sau.

## A. SkillDefinition — field mới (mặc định = như cũ)

| Field | Kiểu | Mặc định | Ý nghĩa |
|---|---|---|---|
| `hitShape` | `SkillHitShape` | `Default` | `Default` = đường cũ. Giá trị mới: `Cone`, `Line`, `Dash`, `Zone`, `Bounce`, `Self` |
| `coneAngle` | float | 90 | Góc quạt (độ) cho `Cone`, bán kính = `hitRadius` |
| `lineLength`, `lineWidth` | float | 3, 0.3 | Dải thẳng từ tâm orbit theo aim (`Line`) |
| `dashDistance`, `dashDuration` | float | 1.5, 0.2 | Dash: quãng đường và thời gian; hit bán kính `hitRadius` dọc đường, mỗi mục tiêu trúng 1 lần |
| `zoneDuration`, `zoneTickInterval` | float | 3, 0.5 | Zone tại điểm hit (dùng ground target nếu `aimable`), mỗi tick gây dame + hiệu ứng trong `hitRadius` |
| `bounceCount`, `bounceRadius` | int, float | 3, 1.5 | Trúng mục tiêu đầu rồi nảy sang con gần nhất chưa trúng, trong `bounceRadius` |
| `hitDelay` | float | 0 | Trễ giữa cast và hit (AoE có cảnh báo); `0` = ngay |
| `warningPrefab` | GameObject | null | VFX cảnh báo hiện trong `hitDelay` (vd `com_RangeAim_3x3`) |
| `autoAimRange` | float | 0 | > 0: khi không có aim chủ động, aim về quái đang chọn / gần nhất trong tầm |
| `targetEffects` | `StatusEffectSpec[]` | rỗng | Hiệu ứng lên mỗi mục tiêu trúng |
| `selfEffects` | `StatusEffectSpec[]` | rỗng | Hiệu ứng lên người cast khi cast thành công |
| `castAnimationStand`, `castAnimationMove` | string | "" | State anim riêng khi cast; rỗng hoặc controller không có state đó → anim cast mặc định |

- **`Self`:** không tìm mục tiêu, chỉ áp `selfEffects` (khiên, buff).
- **Ghép kiểu hit với projectile / chain:** kiểu hit mới không dùng chung với cờ projectile/chain cũ. `OnValidate` cảnh báo nếu bật cả hai.
- **Multi-hit:** dùng lại `chain` sẵn có với `chainSpacing = 0`, tức nổ N lần tại cùng tâm. Không thêm field mới.

## B. Kiểu hit — cấu trúc

- **Interface** `ISkillHitShape`, namespace `Gameplay.Combat.Shapes`. Mỗi kiểu một file: `ConeShape`, `LineShape`, `DashShape`, `ZoneShape`, `BounceShape`, `SelfShape`.
  - Nhận một `SkillCastContext`: caster, stats, vitals, skill, level multiplier, aim, hit center, buffer.
  - Trả về danh sách mục tiêu (hoặc tự đăng ký tác vụ kéo dài).
- **Registry** `SkillHitShapes.Get(SkillHitShape)`. Thêm kiểu mới gồm 3 bước:
  1. thêm giá trị enum;
  2. thêm 1 file implement;
  3. thêm 1 dòng registry.
- **Hình học thuần** trong `SkillShapeRules` (asmdef không phụ thuộc engine, kiểu `System.Numerics.Vector2`). Có test:
  - `IsInCone(origin, forward, point, radius, angle)`
  - `IsInLine(origin, dir, point, length, width)`
  - `NextBounceTarget(from, candidates, alreadyHit, radius)`
  - `DashStep(...)`
- **Tác vụ kéo dài** (`hitDelay`, Zone, Bounce, Dash) đi vào danh sách `ScheduledHit` của `CharacterSkillCaster`.
  - Tick trong `TickProjectilesAuthoritative`, giống `Chain` hiện tại.
  - Tác vụ dừng khi người cast chết hoặc despawn.
- **Dash:**
  - `PlayerMovement` thêm `[Networked] DashTimer`, `DashVelocity`. Trong lúc dash, vận tốc = dash, bỏ input di chuyển, vẫn dùng `MoveWithCollisions` (không xuyên tường).
  - Client dự đoán cùng logic nên không giật.
  - Mỗi tick, caster hit quanh vị trí hiện tại; set chống trúng lặp.

## C. Hiệu ứng trạng thái

- **Data:**
  - `StatusEffectType`: `Slow`, `Stun`, `Knockback`, `Pull`, `Taunt`, `Shield`, `DamageReduction`, `Heal`, `DamageOverTime`, `AttackUp`.
  - `[Serializable] StatusEffectSpec { type, magnitude, duration }`.
- **Ý nghĩa `magnitude` theo loại:**
  - `Slow`, `DamageReduction`, `AttackUp`: tỉ lệ 0..1.
  - `Shield`, `Heal`: tỉ lệ máu tối đa **của người nhận**.
  - `DamageOverTime`: dame mỗi giây, tính theo SkillPower người cast lúc áp.
  - `Knockback`, `Pull`: khoảng cách (đẩy ra xa / kéo về tâm hit).
  - `Taunt`: không dùng.
- **Component mới `CharacterStatus` (NetworkBehaviour)**, gắn cho cả Player.prefab và prefab quái:
  - `[Networked, Capacity(8)] NetworkArray<StatusEntry>` với `{ Type, Magnitude, Until (TickTimer), Source (NetworkId) }`.
  - `[Networked] float ShieldRemaining`.
  - API server: `ServerApply(spec, source, hitCenter)`.
  - Truy vấn (mọi peer): `IsStunned`, `MoveSpeedMultiplier`, `DamageTakenMultiplier`, `AttackMultiplier`, `TauntSource`.
- **Handler:** mỗi loại một `IStatusEffectHandler` riêng (áp tức thì / tick / modifier). Registry giống kiểu hit.
- **Rules thuần `StatusEffectRules`** (có test):
  - **Cộng dồn:** cùng loại thì làm mới thời gian và giữ magnitude lớn hơn.
  - **Miễn nhiễm theo tier:** Boss/MiniBoss miễn `Stun`/`Knockback`/`Pull`, `Slow` × 0.5, `Taunt` vẫn ăn.
  - **Khiên hấp thụ:** dame trừ khiên trước, phần dư mới vào máu.
  - **Giảm dame:** `DamageReduction` nhân vào dame trước khi trừ khiên.
- **Tích hợp:**
  - `CharacterVitals.ApplyDamage` hỏi `CharacterStatus` (giảm dame, khiên). Không có component thì chạy như cũ.
  - `PlayerMovement`: stun → đứng yên; slow → nhân tốc chạy. Client đọc state networked nên dự đoán đúng.
  - `PlayerCombat`: stun → không cast, channel đang chạy thì kết thúc.
  - `EnemyController`: stun → Idle, không đánh, timer gồng bị huỷ; slow → nhân tốc; taunt → mục tiêu = người taunt khi còn sống.
  - Knockback/Pull trên quái: server dời transform, `NetworkTransform` đồng bộ.
  - `AttackUp` dùng hệ stat modifier sẵn có, source `"status"`, áp trên mọi peer từ state networked.
- **VFX trạng thái:**
  - Asset `StatusEffectVisualCatalog` ánh xạ loại → prefab. Mặc định từ bộ `Buff_` (tên đã kiểm tra có trong project):

    | Loại | Prefab |
    |---|---|
    | Stun | `Buff_Stun` |
    | Slow | `Buff_Slow` |
    | Taunt | `Buff_Taunt` |
    | Shield | `Buff_Passive_HolyShield` |
    | DamageReduction | `Buff_ItemFX_HeavyArmor` |
    | DamageOverTime | `Buff_poisonBuff` |
    | AttackUp | `Buff_ATTUp` |
    | Heal | `Buff_ConsHeal` |
    | Knockback, Pull | không có VFX trạng thái (chỉ dời vị trí) |
  - `CharacterStatusView` (client) bật/tắt VFX theo state.

## D. Anim cast theo skill

- `PlayerAnimationController` khi cast:
  - nếu skill có `castAnimationStand`/`Move` và `Animator.HasState` → phát state đó;
  - ngược lại → binding mặc định như cũ.
- Thời gian cast vẫn theo `castDuration`.

## E. Chỉ số theo hệ

- `HeroDefinition` thêm `classStatModifiers` (statId, hệ số nhân). Mặc định rỗng, nên **Hero1 / Hero_Mage không đổi**.
- Áp dạng modifier nhân, source `"hero-class"`, trên mọi peer trong `Spawned()`, sau chỉ số backend (`PlayerServerStats`).
- Kết quả: chỉ số backend vẫn là gốc, hệ số hệ nhân lên trên.

| Hệ | Hệ số |
|---|---|
| Xạ thủ | AttackSpeed ×1.3, MaxHealth ×0.85 |
| Đấu sĩ | MaxHealth ×1.2, Attack ×1.2 |
| Đỡ đòn | MaxHealth ×1.6, Defense ×1.5, MoveSpeed ×0.9 |

## F. Kit 3 hệ

Asset trong `Assets/GameData/Skills/<Hệ>/`, gán vào `Hero_Marksman` / `Hero_Fighter` / `Hero_Tank`. VFX nằm ở `…/prefabs/effects/`.

**🏹 Xạ thủ** (Hero2_Labor, anim `HeroShootAttackStand/Move`)

| Slot | Skill | VFX | Kiểu | Hiệu ứng |
|---|---|---|---|---|
| Thường | FireArrow | Hunt_FireArrow | Projectile 1 mục tiêu, `autoAimRange` 3 | — |
| S1 | FrostSnipe | Hunt_FrostSnipe | Line dài 4, aim kéo-thả | Slow 40% / 2s |
| S2 | FrostTrap | Hunt_FrostTrap | Zone 5s tại điểm chọn, tick 0.5s | Slow 50% / 1s (làm mới mỗi tick) |
| S3 | ElecFall | Hunt_ElecFall | Zone 3s tại điểm chọn, tick 0.3s, dame/tick | — |
| Ult | FireSnipe | Hunt_FireSnipe | Line dài 6, dame rất cao, `hitDelay` 0.3 | Knockback 0.8 |

**⚔️ Đấu sĩ** (Hero3_RedGreen, anim `Skill_Attack1`)

| Slot | Skill | VFX | Kiểu | Hiệu ứng |
|---|---|---|---|---|
| Thường | BasicSlash | Samuri_BasicSlash | Cone 120° bán kính 0.6, nhiều mục tiêu | — |
| S1 | DashSlash | Samuri_DashSlash | Dash 1.5 / 0.2s theo aim | — |
| S2 | RingSlash | Samuri_RingSlash_4x4 | AllInRadius quanh thân, dame lớn | — |
| S3 | StunSlash | Samuri_StunSlash | Cone 100° bán kính 0.8 | Stun 1s |
| Ult | MutiSlash | Samuri_MutiSlash | Chain 6 nhát, spacing 0, interval 0.15s quanh thân | — |

**🛡️ Đỡ đòn** (Hero7, anim mặc định)

| Slot | Skill | VFX | Kiểu | Hiệu ứng |
|---|---|---|---|---|
| Thường | Slash | Swdm_slash | Cone 110° bán kính 0.55, dame thấp | — |
| S1 | Charge | Swdm_charge | Dash 1.8 / 0.25s theo aim | Stun 0.8s |
| S2 | ShieldStart | Swdm_ShieldStart | Self | Shield 25% máu / 4s, DamageReduction 30% / 4s |
| S3 | Push | Kit_Push | AllInRadius quanh thân | Taunt 3s, Knockback 0.6 |
| Ult | Gravity | Kit_Gravity | Ground target, `hitDelay` 0.5 + cảnh báo | Pull 1.0, Taunt 3s, dame |

Mở skill và level-up giữ nguyên hệ thống Lv1/3/5/8, tối đa Lv4.

## G. Tool setup

`GameplayVerticalSliceSetup`, thêm menu `Tools/Gameplay/Setup Class Kits`:

- **Skill asset:** tạo 15 skill asset (chỉ khi chưa có, **không ghi đè số đã chỉnh tay**) và gán vào 3 HeroDefinition.
- **Chỉ số hệ:** ghi `classStatModifiers` của 3 hệ (chỉ khi rỗng).
- **Component:**
  - thêm `CharacterStatus` + `CharacterStatusView` vào Player.prefab và mọi prefab quái trong `EnemySpecs()`;
  - tạo `StatusEffectVisualCatalog`.
- Không đụng Hero1, Hero_Mage, các scene.

## Test

- **EditMode, rules thuần:**
  - hình học Cone/Line/Bounce/Dash;
  - cộng dồn hiệu ứng, miễn nhiễm theo tier;
  - khiên + giảm dame;
  - ánh xạ hệ số chỉ số hệ.
- **Hồi quy:** test asset Hero1_* và Skill 1 có `hitShape = Default`, effect rỗng, không anim riêng (đường cũ không đổi). Toàn bộ suite cũ phải xanh.
- **Kiểm Editor:**
  - script `execute_code` kiểm 3 hero đủ 5 slot, VFX không null, anim state tồn tại trong controller;
  - preview VFX bằng `SkillVisualPreview` + chụp màn hình để chỉnh hướng/scale thô.
- **Chưa kiểm được trong phiên:** trận mạng thật (cần server Fusion), cảm giác điều khiển trên máy. Người dùng test.

## Ngoài phạm vi

- AI quái mới / quái dùng skill (phần ③).
- Pattern boss (④).
- Tool tự gán quái/VFX (⑤).
- Nguyên tố.
- Cân bằng số liệu.
- Anim đánh thường riêng cho Hero7 (không có clip).

## Rủi ro

- **VFX:** hướng, scale, offset của prefab clone khác nhau; cần chỉnh bằng mắt sau khi chạy.
- **Băng thông:** 8 slot trạng thái × mỗi nhân vật × `TickTimer`. Chấp nhận được với số quái hiện tại; tăng capacity nếu cần.
- **Dash:** khi bị stun giữa dash thì dash dừng ngay.
