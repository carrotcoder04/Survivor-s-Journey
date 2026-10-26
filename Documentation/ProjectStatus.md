# Survivor's Journey — Tình trạng dự án

> **Lưu ý (2026-10-26):** Room API ASP.NET (thư mục `Backend/`), X-Player-Id và PlayFab đã bị xoá. Phòng chơi giờ do SurvivalsJourneyServer quản lý qua TCP, xem README. Các mục về Room API bên dưới chỉ còn giá trị lịch sử.

> Cập nhật: 2026-10-14 · Branch: `Nam-Dev` · Commit gốc: `e55d17e5 fix : server room` (+ thay đổi chưa commit của đợt ổn định hoá / vertical slice)
>
> Tài liệu này mô tả **code thực tế** sau đợt sửa: những gì chạy được, những gì đã kiểm thử, những gì vẫn là prototype.

---

## Mục lục

1. [Tổng quan](#1-tổng-quan)
2. [Kiến trúc & luồng end-to-end](#2-kiến-trúc--luồng-end-to-end)
3. [Backend (Room API)](#3-backend-room-api)
4. [Dedicated Server & Fusion](#4-dedicated-server--fusion)
5. [Gameplay vertical slice](#5-gameplay-vertical-slice)
6. [HUD / UI](#6-hud--ui)
7. [Asset tái sử dụng](#7-asset-tái-sử-dụng)
8. [Editor tools & chạy local](#8-editor-tools--chạy-local)
9. [Tests & kết quả kiểm thử](#9-tests--kết-quả-kiểm-thử)
10. [Giới hạn prototype & rủi ro còn lại](#10-giới-hạn-prototype--rủi-ro-còn-lại)
11. [Lịch sử phát triển](#11-lịch-sử-phát-triển)

---

## 1. Tổng quan

| Hạng mục | Chi tiết |
|---|---|
| Thể loại | Game 2D co-op (1–4 người/phòng, cần ≥2 người và tất cả Ready để Start) |
| Engine | Unity **2022.3.50f1**, URP |
| Networking | **Photon Fusion 2.1.3**, **Dedicated Server** (`GameMode.Server` headless / `GameMode.Client`) |
| Backend | ASP.NET Core **.NET 10** — Room API, chạy local |
| Lưu trữ | `InMemoryRoomRepository` (mất khi restart). **Không có DB / không lưu tiến trình người chơi** |
| Hosting | `LocalGameServerAllocator` — khởi chạy `.exe` server trên cùng máy, **1 phòng tại một thời điểm** |
| Định danh | `X-Player-Id` (GUID client tự sinh). **Chỉ dùng cho prototype/debug, không phải xác thực** |
| Nội dung | 1 hero (Hero 1) với basic attack + 4 skill; 20 wave; 9 loại quái/elite/mini boss/boss từ asset có sẵn |

Không dùng và **không bật lại**: PlayFab, MySQL, Azure deployment, Fusion Shared/Host mode, host migration.

---

## 2. Kiến trúc & luồng end-to-end

```
Unity Client (Home) ──HTTP X-Player-Id──► Room API (.NET 10, in-memory) ──Process.Start──► Unity Dedicated Server
      ▲                                     ▲   args: room/session/port/region (không secret)    │
      │                                     │   env : SJ_SERVER_CALLBACK_CREDENTIAL,             │
      │                                     │         SJ_JOIN_TICKET_KEYS (khóa theo phòng)      │
      │                                     └──── callbacks (X-Server-Ticket = credential phòng) ─┘
      └──────── Photon Fusion (SessionName = mã phòng, ConnectionToken = join ticket) ────────────┘
```

1. **Create** — `POST /api/rooms` → mã 6 số, credential callback ngẫu nhiên theo phòng (backend chỉ lưu SHA-256), khóa join-ticket **dẫn xuất theo phòng/session** → allocator chạy server.
2. Server: đọc args + env (rồi xoá env), `fusion-starting` → `StartGame(Server)` → spawn `LobbyManager` → `fusion-ready` (retry).
3. Client poll `GET /api/rooms/{code}` tới `Ready`, gọi `POST /api/rooms/{code}/join` → backend **kiểm tra sức chứa** (connected + reservation) → cấp join ticket HMAC.
4. `OnConnectRequest`: kiểm tra ticket (MAC, hạn, room/session), nonce, **trùng user, trận đã bắt đầu, phòng đầy** → Accept/Refuse.
5. Lobby (4 slot, leader, Ready). Mỗi lần vào/ra, server gửi callback `players` (danh sách userId đã được nhận vào slot).
6. Leader Start → server kiểm tra → `match-started` → Loading → Multiplayer → spawn player theo slot.
7. `MatchDirector` chạy 20 wave; kết quả → màn kết quả 10s → callback `ended` (kèm kết quả + reward) → shutdown → client về Home (scene Home được nạp lại với FusionNetworkRoot mới, hiển thị kết quả).

---

## 3. Backend (Room API)

Thư mục [Backend/SurvivorJourney.Backend](../Backend/SurvivorJourney.Backend). Build: `dotnet build` ✅.

### 3.1 Endpoints

| Endpoint | Rate limit (cấu hình `RateLimits`) | Mô tả |
|---|---|---|
| `POST /api/rooms` | 5/phút **mỗi người chơi** (fallback theo IP) | Tạo phòng + cấp phát server. 202 |
| `GET /api/rooms/{code}` | 120/phút mỗi người chơi | Trạng thái phòng |
| `POST /api/rooms/{code}/join` | 20/phút mỗi người chơi | 200 + join ticket, 404, hoặc **409 có `code`**: `RoomFull`, `MatchStarted`, `RoomClosed`, `RoomNotReady` |
| `POST /api/server-callbacks/{fusion-starting\|fusion-ready\|players\|match-started\|ended\|failed}` | — | Header `X-Server-Ticket` = credential theo phòng. Idempotent |
| `/health/live` | — | Process sống |
| `/health/ready` | — | **Kiểm tra thật** (`RoomBackendReadinessCheck`): có `ROOM_JOIN_TICKET_SECRET`, `PublicBackendBaseUrl` hợp lệ, file exe server tồn tại. 503 nếu thiếu |

### 3.2 Credential của Dedicated Server (thay ticket 180s cũ)
- Mỗi phòng có **credential callback ngẫu nhiên 256-bit** (`ServerCallbackTokenFactory`), backend chỉ lưu hash SHA-256 + hạn `ServerCallbackCredentialLifetimeMinutes` (mặc định 180 phút ≥ Ready timeout 30 phút + InGame timeout 90 phút).
- Gắn chặt với `roomCode` + `serverId` + `serverSessionId`; credential phòng khác hoặc sai id → 401. Không còn hết hạn giữa trận.
- Server **không còn nhận secret toàn cục**: `SERVER_TICKET_SECRET` bị bỏ; khóa join ticket truyền cho server là `HMAC(ROOM_JOIN_TICKET_SECRET, "sj-join-ticket-room-key|room|session")` — lộ khóa này chỉ giả được ticket của chính phòng đó.
- Secret đi qua **biến môi trường của process con** (không hiện trong command line), server đọc xong thì xoá khỏi env. Không ghi credential/ticket vào log.

### 3.3 Vòng đời phòng & dọn phòng kẹt
```
Allocating → ServerStarting → FusionStarting → Ready → InGame → Ended
                                         ↘ Failed (từ mọi trạng thái chưa kết thúc)
```
`RoomCleanupService` (mỗi 30s) đánh `Failed` + giải phóng server khi:

| Điều kiện | Lý do |
|---|---|
| Allocating > `AllocationTimeoutSeconds` (120) | `AllocationTimedOut` |
| ServerStarting/FusionStarting > `FusionStartupTimeoutSeconds` (60) | `FusionStartupTimedOut` |
| Ready > `ReadyRoomTimeoutSeconds` (1800) | `ReadyTimedOut` |
| InGame > `InGameTimeoutMinutes` (90) | `MatchTimedOut` |
| Process server local đã thoát mà không callback (> `ServerProcessExitGraceSeconds`) | `ServerProcessExited` |
| Credential hết hạn | `ServerCredentialExpired` |

Khi chính server báo `ended`/`failed`, backend chờ `ServerShutdownGraceSeconds` (15s) để server tự tắt Fusion (client bị ngắt êm) rồi mới force-release nếu process còn chạy. Phòng do backend tự đánh Failed (timeout) được giải phóng ngay.

Phòng `Ended/Failed` bị xoá sau `EndedRoomRetentionMinutes`. Callback đến sớm (trước khi `AllocateAsync` trả về) được giữ nguyên, kể cả `failed` (không còn bị xoá `FailureReason`). Callback lặp lại trả `204` không có tác dụng phụ; `ended` lần sau không ghi đè kết quả lần đầu.

### 3.4 Sức chứa
Backend biết số người chơi thật nhờ callback `players`. Join ticket chỉ được cấp khi `connected ∪ reservation chưa hết hạn < MaxPlayers`; người đã giữ chỗ luôn lấy lại được ticket. Server vẫn kiểm tra lại khi kết nối.

### 3.5 Kết quả trận
`ended` mang `result` (`Victory/Defeat`, số wave, cấp đội, reward từng người). Backend chỉ **kiểm tra hình dạng** và chỉ giữ reward cho user đã từng có trong phòng; lưu tạm trên `Room.MatchResult` (in-memory). **Chưa có nơi lưu tiến trình vĩnh viễn** (cần DB/dịch vụ — ngoài phạm vi).

### 3.6 Code cũ
Các file PlayFab / MySQL / server-ticket toàn cục vẫn nằm trên đĩa nhưng **bị loại khỏi build** bằng `<Compile Remove>` trong `SurvivorJourney.Backend.csproj` (phiên làm việc không được phép xoá file). Có thể xoá: `Infrastructure/**`, `Services/PlayFab*.cs`, `Services/IPlayFabServerAllocator.cs`, `Configuration/PlayFabOptions.cs`, `Models/GameServerHostingMode.cs`, `Services/ServerTicketService.cs`, `Services/IServerTicketService.cs`, `Models/ServerTicketClaims.cs`. `.gitignore` đã có ngoại lệ `!Backend/**/*.csproj`. [AzureContainerAppsDeployment.md](AzureContainerAppsDeployment.md) đã được đánh dấu **lỗi thời**.

### 3.7 Cấu hình (`appsettings.json` / env)
`GameServer:*` (URL public, region mặc định, MaxPlayers, các timeout ở trên, `LocalServerExecutablePath`, `LocalServerPort`), `RateLimits:*`, `ROOM_JOIN_TICKET_SECRET` (+ `ROOM_JOIN_TICKET_PREVIOUS_SECRET` khi xoay khóa). Region: client gửi rỗng → backend dùng `DefaultPhotonRegion` (một nguồn duy nhất).

---

## 4. Dedicated Server & Fusion

| File | Thay đổi chính |
|---|---|
| `DedicatedServerLaunchOptions` | Đọc args một lần; `IsDedicatedServerProcess` **được cache** (Render không quét args mỗi frame). Secret từ env. Bỏ mã phòng mẫu `541940`. Thêm `-maxPlayers` |
| `DedicatedServerBootstrap` | Chạy trên **GameObject riêng** (runner phá huỷ FusionNetworkRoot khi shutdown → trước đây coroutine báo `ended`/`Quit` có thể chết giữa chừng). Gửi `players`, `match-started`, `ended` (kèm kết quả), retry callback lỗi mạng/5xx |
| `FusionLauncher` | `_admittedUsers` (theo slot lobby) + `_pendingAdmissions` (hết hạn 30s) thay `_connectedUserIds`: **rời phòng / bị từ chối → được vào lại**; user không bị đánh dấu khi lobby từ chối; từ chối sớm khi trận đã bắt đầu/đầy/trùng user. Client shutdown (kể cả `ShutdownReason.Ok`) → **luôn nạp lại Home** với root mới + thông báo |
| `LobbyManager` | `LobbyStartBlocker` (NotRoomLeader / NotEnoughPlayers / PlayersNotReady / MatchAlreadyStarted); server gửi RPC lý do về **đúng người yêu cầu**; UI hiển thị lý do thật |
| `FusionInputCollector` | `NetworkButtons`: J = basic attack, Space/1 = Skill 1 (như cũ), Q/2, E/3, R/4 = Skill 2/3/Ultimate; nút HUD dùng `PressFromUi` |
| `PlayerMovement` | Di chuyển kinematic **có va chạm** (cast Rigidbody2D + trượt theo tường) trong tick; actor networked (player/quái) không chặn nhau. Bỏ màu debug theo `HasStateAuthority`. Camera theo **local player (`HasInputAuthority`)** |
| `RoomApiClient` | Map mã 409 sang thông báo tiếng Việt cụ thể |

Ghi chú: `DedicatedServerTicketValidator.cs` chỉ còn comment (không xoá được file trong phiên) — có thể xoá.

---

## 5. Gameplay vertical slice

### 5.1 Nguồn sự thật
Mọi trạng thái gameplay do **Dedicated Server** ghi qua `[Networked]`; client chỉ gửi input/RPC yêu cầu. RPC chỉ dùng cho yêu cầu ngắn (chọn level-up, Ready/Start, lý do từ chối). Client vào muộn đọc được trạng thái hiện tại từ networked state.

| Component | Vai trò | State đồng bộ |
|---|---|---|
| `MatchDirector` (scene NetworkObject, Multiplayer) | Phase, 20 wave, spawn, boss, EXP đội, level-up, thắng/thua, báo `ended` | Phase, WaveNumber, WavesCleared, EnemiesAlive/LeftToSpawn, TeamLevel/Exp/ExpToNext, PendingLevelUps, LevelUpRoundLevel, Choices, BossId, timers |
| `EnemyController` (thêm vào prefab quái có sẵn) | AI server: đuổi player gần nhất, windup → đánh (kiểm tra tầm lúc ra đòn), chết → báo director một lần → despawn | state, facing, attack sequence, definition index, spawn serial |
| `PlayerCombat` | Basic attack + 4 skill: mở khoá, cooldown `TickTimer` theo slot, mana, cast | cooldowns, durations, cast active/slot/sequence |
| `PlayerProgression` | Skill level/unlock, lựa chọn level-up, stat boost, reward trong trận | skill levels[4], stat picks, offers[3], awaiting, gold, item counts, chests |
| `CharacterVitals` | HP/MP/Dead + **Max HP/MP networked**, team (Players/Enemies), hồi mana theo stat `ManaRegen` | current/max HP/MP, dead |
| `LootDrop` (thêm vào prefab loot có sẵn) | Drop/rương do server roll; người đầu tiên chạm nhặt **đúng một lần** | position, kind, tier, amount, collected, collectedBy |

### 5.2 Wave (dữ liệu: `Assets/GameData/Match/MatchConfig_CoopRun.asset`)
1–4 quái thường · 5 mini boss · 6–9 thường mạnh hơn · 10 boss · 11–14 mạnh hơn · 15 mini boss · 16–19 đông hơn + Elite · 20 boss cuối. Boss/mini boss được xếp cuối hàng đợi (xuất hiện sau quân con). `MatchConfig.Validate` + test `WavePlan_MatchesTheTwentyWaveDesign` kiểm tra cấu trúc. Spawn chỉ xảy ra trong `FixedUpdateNetwork` của server theo Phase → không lặp do callback/RPC/scene transition.

### 5.3 EXP & level đội
EXP chung: quái thường < elite < mini boss/boss + thưởng hoàn thành wave. Mỗi kill có id duy nhất (spawn serial) qua `OneTimeGrantRegistry` + cờ networked trên quái → **không cộng hai lần**. Lên cấp → phase `LevelUpChoice` (cả đội tạm dừng), mỗi người nhận 3 lựa chọn riêng; hết `levelUpChoiceTimeoutSeconds` (15s, cấu hình) → server tự chọn lựa chọn đầu tiên. UI hiển thị đếm ngược và số người đã chọn.

### 5.4 Bốn skill
Skill 1 có sẵn ở Lv1; Lv3 mở Skill 2 **hoặc** 3; Lv5 mở skill còn lại; Lv8 mở Ultimate; skill tối đa Lv4. Mọi skill người chơi được quyền mở **luôn có trong lựa chọn** và đứng đầu danh sách (bỏ qua ở Lv3 thì Lv4+ vẫn được đề nghị) → random/timeout không khoá người chơi khỏi bộ skill. Server kiểm tra lại mọi lựa chọn (`SkillProgressionRules.CanApply`).

### 5.5 Combat
`CharacterSkillCaster` cast theo `SkillDefinition` (data): `ClosestSingle` (giữ nguyên hành vi Fire Blow) hoặc `AllInRadius`; nguồn sát thương SkillPower (`CalculateSkill`) hoặc AttackPower (`CalculateBasicAttack` – basic attack đã dùng công thức `Attack`). Basic attack: cooldown = 1/AttackSpeed, cần mục tiêu trong tầm. **Không còn bắn đồng đội** (lọc theo team). Client không gửi damage.

### 5.6 Reward
Bảng tỉ lệ loại reward (data `Assets/GameData/Rewards`): Thường 70/25/5 · Mini boss 40/40/15/5 · Boss 25/40/25/10. Bậc: Xám, Xanh lá, Xanh dương, Tím, Vàng, Đỏ — **trọng số theo bậc và số lượng là placeholder** trong asset. Mini boss rơi rương đội (mỗi người một lượt roll). Boss cuối: **rương đảm bảo hiếm** riêng cho từng người, tách khỏi bảng rơi. Random chỉ ở server; nhặt/nhận được chặn trùng.

### 5.7 Thắng / thua
Thắng: dọn sạch wave 20 (boss cuối). Thua (**đề xuất mới, chưa có trong dự án trước đó**): tất cả người chơi đang trong trận đều gục. Người gục được hồi sinh 50% HP khi wave mới bắt đầu (cấu hình, giá trị tạm). Kết quả chốt một lần → dừng spawn, khoá gameplay, màn kết quả 10s → `ended` → shutdown. Toàn bộ người chơi rời → `ended` (`AllPlayersLeft`).

### 5.8 Giá trị tạm (cần game design chốt)
Số quái/wave, hệ số máu/sát thương, EXP, đường cong level (50 × 1.3^n, max 20), chỉ số quái, chỉ số/mana/cooldown 3 skill mới, stat boost, drop chance, số lượng/bậc reward, timeout level-up, hồi sinh giữa wave, `ManaRegen` 4/s.

---

## 6. HUD / UI

- `GameplayHudController` (trên `GameplayHUD`, Multiplayer): wave, phase/đếm ngược, Lv + thanh EXP đội, HP/MP local, thanh HP boss/mini boss, bảng LevelUp (3 lựa chọn + timeout + tiến độ), bảng Victory/Defeat + reward. Chỉ đọc network state.
- `SkillButtonView` trên prefab `SkillButton` / `BasicAttackButton` có sẵn: icon (khoá/thiếu mana), **cooldown thật** (bỏ chữ "12"), vòng `SegmentedRingGraphic` = level skill 1–4, nút "+" khi server đang đề nghị mở/nâng skill đó.
- `PlayerHeadBarView` trên HeadBar có sẵn của Player: tên (từ lobby), HP, MP, cấp đội.
- Home hiển thị lý do kết thúc phiên (rời phòng, kết quả trận, server đóng).

---

## 7. Asset tái sử dụng

| Mục đích | Asset có sẵn |
|---|---|
| Player | `Assets/Prefabs/Player.prefab`, `Assets/Animation/Hero1_Controller.controller` (Idle, Run, HeroSkillAttackStand/Move, Death) |
| Skill 1 | `Assets/Resources/Skill1.asset` (Fire Blow) + `Assets/Prefabs/Skill/Hero 1/Fire_Blow.prefab` |
| Skill 2 | `Assets/Skills/Skill_Slash.asset` (trước đây không dùng) + `Assets/Clone/GameObject/Slash.prefab` |
| Skill 3 / Ultimate | VFX `…/prefabs/effects/BSlime_fireExplo_6x6.prefab`, `BSlime_fireExplo_8x8.prefab` (data mới trong `Assets/GameData/Skills`) |
| Basic attack | VFX `…/prefabs/effects/FireHit_Melee.prefab`. **Hero 1 không có clip đánh thường** → thân giữ animation di chuyển, chỉ phát VFX (tạm) |
| Animation skill 2–4 | Dùng lại `HeroSkillAttackStand/Move` (tạm, chưa có clip riêng) |
| Quái thường | `…/avatar/w1/Slime_Green`, `GoblinShields_Blue`, `SlimeSorcerer_Blue` |
| Elite | `…/avatar/w1/Slime_Red`, `GoblinShields_Red` |
| Mini boss | `…/avatar/miniboss/Lizard_Yellow_MiniBoss` (wave 5), `Giant_Blue_MiniBoss` (wave 15) |
| Boss | `…/avatar/boss/World1_Boss` (wave 10), `FireSlimeBoss` (wave 20) |
| Loot | `…/prefabs/item/Drop_Gold`, `Drop_Elem`, `TreausureBox1` (trang bị), `TreausureBox2` (rương mini boss), `TreausureBox4` (rương boss cuối, state `Open`) |

(`…` = `Assets/Clone/PhysicsMaterial2D/Resources/prefabs`.) Trên prefab quái/loot chỉ **thêm** NetworkObject (+NetworkTransform, Rigidbody2D kinematic, CharacterStats, CharacterVitals, EnemyController / LootDrop) và **gỡ component script bị thiếu** (script gốc không có trong project). Rig, sprite, hierarchy, Animator giữ nguyên. Animator state được kiểm tra bằng `Animator.HasState`; World1_Boss và FireSlimeBoss không có `Normal_Attack1(_Ready)` → dùng `Skill_Attack1` / `Idle`. Hướng nhìn quái dùng `flipX` (giả định sprite gốc nhìn sang phải — cần kiểm tra bằng mắt).

---

## 8. Editor tools & chạy local

| Menu | Chức năng |
|---|---|
| `Tools/Gameplay/Setup Co-op Vertical Slice` | Idempotent: tạo/cập nhật data (`Assets/GameData`), gắn component mạng vào prefab quái/loot, Player, SkillButton, dựng HUD + `MatchDirector` trong Multiplayer. Không ghi đè số liệu skill/reward đã chỉnh tay |
| `Tools/Gameplay/Validate Match Config` | Kiểm tra config theo thiết kế 20 wave |
| `Build/Build Dedicated Server (Windows 64)` | → `Builds/DedicatedServer/SurvivorsDedicatedServer.exe` |
| `Build/Build Local Test Client (Windows 64, Development)` | → `Builds/Client/SurvivorsClient.exe` |
| `Tools/Fusion/Configure Dedicated Server Entry Points` | Đã cập nhật (bootstrap giờ được tạo lúc chạy) |

**Chạy local:** build server → đặt `GameServer__LocalServerExecutablePath` (đường dẫn exe) → `dotnet run` trong `Backend/SurvivorJourney.Backend` (`http://localhost:5080`) → 2 client (ParrelSync hoặc build dev với `-playerSlot 1/2`).

**Smoke test tự động (công cụ test local):** `SurvivorsClient.exe -smokeTest host|guest -smokeRoomFile room.txt -playerSlot N [-smokeQuitAfter s] [-smokeHoldStart s] -batchmode -nographics` — `SmokeTestDriver` tự Create/Join, Ready/Start, bot di chuyển + giữ mọi nút đánh; host chọn level-up ngay, guest không chọn (kiểm tra timeout). Không hoạt động khi thiếu `-smokeTest`.

---

## 9. Tests & kết quả kiểm thử

| Bộ test | Kết quả |
|---|---|
| `dotnet build` backend | ✅ |
| `Backend/SurvivorJourney.Backend.Tests` (xUnit, 15 test): callback sau 10/70 phút vẫn hợp lệ, credential hết hạn/khác phòng bị từ chối, callback sớm, `ended` idempotent + reward chỉ cho người trong phòng, secret không có trên command line, sức chứa/reservation/vào lại, refuse khi InGame, cleanup Ready/InGame/process chết, ticket backend ↔ khóa phòng của server, rate limit theo người chơi | ✅ 15/15 |
| Unity EditMode (`SurvivorJourney.Tests`, 21 test: 9 cũ + 12 mới về EXP/level, mở skill Lv3/5/8, giới hạn Lv4, CanApply, tỉ lệ reward, grant một lần, cấu trúc wave) | ✅ 21/21 |
| Smoke HTTP backend thật (live/ready/401/429 theo người chơi/502 khi chưa có exe) | ✅ |
| Kiểm thử mạng 1 server + 2 client | xem mục 9.1 |

### 9.1 Kiểm thử mạng (thật: backend local + Dedicated Server build + 2 client build, Photon Cloud region `asia`)

Chạy bằng `SmokeTestDriver` (bot) — không có người chơi thật thao tác UI, không kiểm tra hình ảnh/animation bằng mắt.

| # | Kịch bản | Kết quả |
|---|---|---|
| 1 | Create room → backend chạy server → `fusion-starting`/`fusion-ready` → `Ready` (~16s); 2 client join bằng ticket | ✅ |
| 2 | Lobby: Ready / Start (Start bị chặn với lý do `NotEnoughPlayers` / `PlayersNotReady` cho tới khi đủ) → `match-started` | ✅ |
| 3 | Cả 2 client cùng vào Multiplayer, cùng thấy phase/wave/team level/EXP | ✅ |
| 4 | Giết quái: EXP +10 một lần (cả 2 client cùng giá trị) | ✅ |
| 5 | Level-up: host chọn ngay; guest không chọn → hết 15s server tự chọn; Skill 2 mở ở Lv3, Skill 3 ở Lv5 (`skills=1/1/1/0`) | ✅ (Lv8/Ultimate và giới hạn Lv4 chỉ được kiểm bằng unit test — bot thua trước Lv8) |
| 6 | Server xác nhận skill/cooldown/mana (mana giảm/hồi đúng), quái gây sát thương, HP giảm, chết | ✅ |
| 7 | Wave 1→5, mini boss xuất hiện ở wave 5 (`MiniBoss 'Thằn Lằn Vàng' appeared`), không spawn lặp | ✅ |
| 8 | Thua (cả đội gục) → màn kết quả → `ended (Defeat)` → backend `InGame → Ended (Defeat)` → server tự thoát → **cả 2 client về Home** với "Trận đấu kết thúc: THẤT BẠI." | ✅ — **Victory chưa được kiểm thử thật** (bot không qua nổi mini boss với chỉ số tạm) |
| 9 | Rời lobby rồi join lại cùng user id → được nhận lại; trận bắt đầu bình thường. Tất cả rời → `ended (AllPlayersLeft)`, phòng không kẹt | ✅ |
| 10 | Callback `ended` gửi ~11 phút sau khi cấp credential (> 180s cũ) vẫn được chấp nhận | ✅ (+ unit test mô phỏng 70 phút và hết hạn) |
| — | Sức chứa: 4 join ticket rồi người thứ 5 → `409 RoomFull`; phòng trống quá timeout → `Ended (EmptyRoomTimeout)`; secret không xuất hiện trong command line của process server | ✅ |

**Lỗi do chính đợt sửa này gây ra và đã được phát hiện + sửa nhờ test mạng:**
- `PlayerMovement` (nằm trên object con "Movement") di chuyển transform của chính nó thay vì body gốc → player đứng yên. Đã sửa dùng `rb.transform`.
- Client không tự shutdown runner khi mất kết nối tới server (Fusion báo `Disconnected: Timeout` nhưng không shutdown) → kẹt ở màn kết quả. Đã sửa: `OnDisconnectedFromServer` chủ động shutdown → về Home.
- Backend kill process server ngay khi nhận `ended` nên server không kịp đóng Fusion êm. Đã thêm `GameServer:ServerShutdownGraceSeconds` (15s) trước khi force-release.

Chưa kiểm thử thật: Victory/rương boss cuối, mở Ultimate Lv8 trong trận, client rời giữa trận rồi thử vào lại (bị từ chối theo quy tắc — chỉ kiểm bằng code/unit test backend), ParrelSync Editor (chỉ dùng build).

---

## 10. Giới hạn prototype & rủi ro còn lại

- `X-Player-Id` **không phải xác thực**; ai cũng mạo danh được. Cần auth thật trước khi online.
- `LocalGameServerAllocator`: chỉ 1 phòng/lúc, chỉ máy local; chưa có hosting production.
- `InMemoryRoomRepository`: mất phòng khi restart, không scale nhiều instance. Kết quả/reward trận chỉ giữ tạm trong phòng — **không có lưu tiến trình vĩnh viễn**.
- Chưa có reconnect giữa trận (join sau khi Start bị từ chối có thông báo rõ).
- Cân bằng tạm quá khó: 2 bot thua ở wave 4–5 (mini boss ~980 HP). Cần designer chỉnh `MatchConfig`/profile quái.
- `-batchmode` build trên clone bỏ qua chặn lưu asset của ParrelSync chỉ trong lúc chạy `GameplayVerticalSliceSetup.RunBatch` (EditorPrefs được khôi phục sau đó).
- Không có va chạm player↔quái (cố ý, tránh client tự quyết đẩy nhau); quái di chuyển thẳng, chưa né vật cản.
- Prediction client chỉ cho di chuyển và hiệu ứng cast; cooldown/HP/mana trên HUD theo state server.
- Số liệu cân bằng là placeholder (mục 5.8). Scale VFX skill 3/4 chưa được chỉnh bằng mắt.
- Code cũ không xoá được trong phiên: xem mục 3.6 và 4.

---

## 11. Lịch sử phát triển

| Commit | Nội dung |
|---|---|
| `bb7f58d3` → `b78c3709` | Khung Unity, Fusion, animation, HUD mockup, skill Fire Blow, stat system |
| `44f1b341` | Backend ban đầu (PlayFab/MySQL/Azure) |
| `e55d17e5` | Chuyển sang Dedicated Server + backend in-memory/local |
| (chưa commit) | Ổn định backend/server lifecycle, sửa lỗi mạng, vertical slice gameplay (mục 3–7) |
