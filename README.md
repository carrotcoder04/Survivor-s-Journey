# Survivor's Journey

Game co-op 2D (1–4 người/phòng). Unity 2022.3.50f1 + Photon Fusion 2.1.3 (Dedicated Server, `GameMode.Server`)
và backend **SurvivalsJourneyServer** (.NET 10, TCP, MySQL).

~~~text
Unity Client ──TCP──> SurvivalsJourneyServer (tài khoản, nhân vật, kho đồ, Game Session Manager)
     │                        │  AssignMatch / MatchReady / MatchPlayers / MatchStarted / MatchClosed
     │                        ▼
     └──Fusion (Photon Cloud)──> Unity Dedicated Server (Editor bật chế độ server, hoặc bản build)
~~~

- Backend giữ dữ liệu bền và quyết định ai vào phòng nào. Không chạy realtime.
- Dedicated Server là authority của sảnh chờ và trận đấu. Không ghi dữ liệu bền.
- Client không tự quyết sát thương hay phần thưởng.

## Luồng phòng chơi

1. Dedicated Server kết nối TCP như client thường rồi gửi `ServerLogin` với secret chung
   (`Match:ServerSecret` của backend). Backend ghi nhận server ở trạng thái rảnh.
2. Người chơi đăng nhập (Boot → Auth → Home), bấm **Chơi** để mở sảnh chờ: danh sách phòng đang mở,
   Làm mới, Ghép nhanh, Tạo phòng, Vào bằng mã 6 số.
3. Tạo phòng: backend lấy một server rảnh, sinh mã phòng + MatchId, gửi `AssignMatch` kèm key ký vé riêng
   cho trận. Server mở session Fusion tên là mã phòng rồi báo `MatchReady`. Không còn server rảnh thì
   client nhận thông báo "Hiện không có máy chủ trống".
4. Backend trả vé vào phòng (HMAC, hạn 60 giây, gắn mã phòng + MatchId + CharacterId, mang tên và hệ nhân vật).
   Client vào session bằng `GameMode.Client` với vé làm connection token; server kiểm tra vé trong `OnConnectRequest`.
5. Trong phòng: 4 slot (tên + hệ), chủ phòng luôn Ready, người khác bấm Ready, chủ phòng bấm Start.
   Số người tối thiểu để Start lấy từ backend (`Match:MinPlayersToStart`, đặt 1 khi test một mình).
6. Server báo `MatchPlayers` khi có người vào/ra, `MatchStarted` khi Start, `MatchClosed` khi session kết thúc
   (hết trận, mọi người rời, phòng trống quá `Match:EmptyRoomTimeoutSeconds`). Sau đó server tải lại Home và
   rảnh trở lại, không thoát Editor.

Hết trận (thắng hay thua), server gửi `MatchResult` (vàng, item, bình đã dùng) trước `MatchClosed`; backend cộng
thưởng, exp và trừ bình vào nhân vật thật rồi báo người chơi qua `MatchReward`.

## Cấu trúc mã nguồn (`Assets/Scripts`)

~~~text
Core/            BaseBehaviour, Services (GameServices), Localizations
Data/Models/     model dùng chung với backend (Character, Item, ...), giữ đúng thứ tự field
Network/         kết nối TCP tới backend
  Connection/    TcpConnection, ClientConnection, địa chỉ server
  Manager/       NetworkManager (partial theo chức năng: Character, Inventory, Room, Social, GameServer, Admin)
  Messages/      message MemoryPack, khớp SurvivalsJourneyServer/Network/Messages
  Session/, Handshake/, Extensions/
Multiplayer/     hạ tầng Photon Fusion
  Launch/        Launcher, FusionLauncher, ClientLauncher, chuyển scene
  DedicatedServer/  bootstrap server, vé vào phòng
  Lobby/         LobbyManager, sinh nhân vật, PlayerPrefabCatalog
  Input/         input mạng
Gameplay/        luật và đối tượng trong game
  Player/, Enemies/, Characters/, Skills/, Combat/, Status/, Match/, Camera/, Feedback/, Environment/
  Data/          ScriptableObject cấu hình (MatchConfig, HeroDefinition, ...)
  Stats/, Progression/, ResourcePools/, Combat/Rules/  assembly thuần logic (asmdef)
  Items/, Preview/, Boot/ (Boot, Auth), Home/ (map sảnh)
UI/
  Common/        thành phần dùng chung (ButtonFeedback, SafeArea, UiFx, CharacterPreview, ...)
  Hud/           HUD trong trận
  Match/         chọn nội tại, bảng thuộc tính, phần thưởng cuối trận
  Home/          Shop/ (túi, kho, shop, ghép, nâng cấp), Room/ (sảnh chờ), Social/ (bạn bè, xếp hạng)
Editor/          SceneSetup/ (dựng scene, UiSkin), Tools/, Items/ (Item Editor, cheat)
~~~

Namespace giữ như cũ (không theo thư mục) để không đổi tham chiếu của Fusion và các script trong scene.

## Đa ngôn ngữ (Tiếng Việt / English)

- Người chơi đổi ngôn ngữ bằng nút **Ngôn ngữ** ở màn Đăng nhập (góc trên phải) và trên HUD của Home (dưới Trò chuyện).
  Lựa chọn lưu trong PlayerPrefs (`Survivor.Language`) và được gửi lên server để tin nhắn từ server cũng đổi theo.
- Bản dịch nằm ở `Assets/Resources/Localizations/Vietnamese.asset` và `English.asset` (key → câu). Trong code dùng
  `Loc.Get("key")` hoặc `Loc.Get("key", thamSo...)` với câu có `{0}`, `{1}`. Thiếu key ở một ngôn ngữ thì hiện bản tiếng Việt.
- Chữ cố định đã đặt sẵn trong scene (nhãn nút, tiêu đề) được `SceneTextLocalizer` tự dịch nếu nội dung trùng một câu
  trong file ngôn ngữ, không cần gắn component. UI dựng bằng code thì gọi `SceneTextLocalizer.Localize(root)` sau khi dựng.
- Thêm ngôn ngữ mới: tạo asset Language (menu Localizations/Language), chọn `LanguageType`, rồi thêm vào `LanguageManager`.
- Nút "Load Remote Texts" (Google Sheet) chỉ ghi đè các key có trên sheet, key chỉ có trong asset được giữ lại.

## Chạy local

### Backend

Trong `SurvivalsJourneyServer`, `appsettings.Development.json` cần:

~~~json
"Match": { "ServerSecret": "dev-server-secret", "MinPlayersToStart": 1 }
~~~

Chạy server (`dotnet run`, môi trường Development). Không commit secret của môi trường thật.

### Unity

1. Chạy một lần `Tools > Network > Setup Services & Boot/Auth Scenes` và `Tools > Network > Setup Home Lobby`.
2. Mở bản clone ParrelSync (hoặc Editor thứ hai) làm Dedicated Server:
   - Clone ParrelSync có argument chứa `server` luôn chạy ở chế độ server, hoặc
   - bật `Tools > Network > Run As Dedicated Server` trong Editor đó.
   Secret mặc định là `dev-server-secret`; đổi ở `Tools > Network > Dedicated Server Secret...`.
3. Play từ scene **Boot** trên Editor server: log `[SERVER] Registered with the backend ... Idle`.
4. Play từ scene **Boot** trên Editor client, đăng nhập, bấm Chơi → Tạo phòng hoặc Ghép nhanh.
   Mỗi Editor server chạy một phòng; muốn nhiều phòng cùng lúc thì mở thêm server.

Bản build server: tham số `-server` (hoặc build `UNITY_SERVER`), secret qua `-serverSecret <secret>` hoặc biến môi
trường `SJ_GAME_SERVER_SECRET`, cổng Fusion qua `-port` (mặc định 27015). Bản build headless macOS/Linux để sau.

## Không commit

~~~text
Match:ServerSecret của môi trường thật
Connection string database
TLS certificate
~~~
