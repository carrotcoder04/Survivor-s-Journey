# Survivor's Journey — Fusion Dedicated Server

Tài liệu vận hành cho luồng multiplayer hiện tại.

~~~text
Unity Client
  -> Room API ASP.NET Core
  -> PlayFab Multiplayer Servers hoặc Local allocator
  -> Unity Dedicated Server headless
  -> Photon Cloud / Fusion
  -> Unity Client
~~~

Người tạo phòng không là Host. Unity client luôn kết nối Fusion bằng
GameMode.Client. Backend tạo room, yêu cầu Dedicated Server, theo dõi trạng
thái và cấp admission ticket. Dedicated Server chạy GameMode.Server và là
authority của lobby/trận đấu.

Tài liệu PlayFab chi tiết: [Documentation/PlayFabDedicatedServerSetup.md](Documentation/PlayFabDedicatedServerSetup.md).

## Trạng thái hiện tại

### Đã có

- API tạo room và lấy trạng thái room.
- Room code sáu chữ số, PlayFab Session ID dạng GUID, state machine:
  Allocating -> ServerStarting -> FusionStarting -> Ready -> InGame -> Ended
  hoặc Failed.
- Local allocator tự mở Dedicated Server executable; creator poll backend và
  tự join khi room Ready.
- PlayFab allocator giữ title secret ở backend, không đưa vào Unity client.
- Dedicated Server đọc metadata, khởi động Fusion và callback lifecycle.
- Admission ticket được kiểm tra trước khi server Fusion nhận client.
- Callback fusion-ready có timeout/retry; server không tắt cả room chỉ vì một
  client bị từ chối.

### Không được xem là production-ready

Không được chỉ đổi HostingMode sang PlayFab rồi public API. Các việc sau bắt
buộc hoàn tất trước khi mời người chơi thật:

| Mức | Việc còn thiếu | Lý do |
| --- | --- | --- |
| P0 | Đăng nhập/xác thực account thật | Hiện display name được dùng làm player ID; backend không được tin ID do client tự gửi. |
| Hoàn tất | MySQL implementation cho IRoomRepository | Room, allocation và match-control state có durable persistence khi API restart. |
| P0 | Redis/distributed lock/rate limit | Cần khi chạy nhiều API replica hoặc chống spam tạo room. |
| P0 | API container, HTTPS, forwarded headers, secret store | Không public dotnet run trực tiếp từ PC cá nhân. |
| P0 | Wire gameplay game-over vào DedicatedServerBootstrap.EndMatch | Hiện room tự kết thúc khi mọi người rời hoặc timeout; game-over gameplay chưa gọi EndMatch. |
| P0 | Log, metrics, alert, backup và cost guard | Phải phát hiện MPS allocation/server treo/callback lỗi. |
| P1 | Idempotency key, quota room/user, one-time ticket | Chống retry mạng hoặc abuse tạo nhiều allocation tốn tiền. |
| P1 | Reconcile worker với PlayFab | Phục hồi orphan allocation khi API restart/callback thất bại. |
| P1 | CORS allow-list WebGL, privacy policy, Terms, crash reporting | Cần cho web/store release. |

## Yêu cầu môi trường

- Unity 2022.3.50f1.
- Photon Fusion 2.1.3 và Photon AppId hoạt động.
- .NET 10 SDK; backend target net10.0.
- Windows để build Dedicated Server theo menu hiện có.
- Với PlayFab thật: title có Multiplayer Servers/billing/quota và Unity GSDK
  đã import.
- Build Settings phải giữ ba scene Home, Loading và Multiplayer. Dedicated
  Server chuyển qua Loading rồi Multiplayer khi Room Leader bắt đầu trận.

Không commit hoặc gửi qua chat:

~~~text
PLAYFAB_SECRET_KEY
ROOM_JOIN_TICKET_SECRET
database/Redis connection string
TLS certificate
~~~

## Chạy local để kiểm tra flow

Local mode vẫn dùng Photon/Fusion thật, nhưng backend tự mở Dedicated Server
trên máy thay vì gọi PlayFab.

Không còn đường test `GameMode.Host`. Kể cả khi test local, người tạo và người
vào đều là `GameMode.Client`; chỉ Dedicated Server local chạy
`GameMode.Server` và giữ State Authority. Nếu Room API không chạy, UI báo lỗi
thay vì âm thầm đổi người tạo thành Host.

Việc này làm hai người chơi có cùng vai trò mạng và cùng đi qua mô phỏng server.
Nó không thể ép RTT vật lý bằng nhau: nếu Dedicated Server chạy trên máy người
tạo, người đó vẫn có đường mạng ngắn hơn người ở máy khác. Muốn so sánh latency
công bằng, chạy cả hai client trên cùng máy/LAN hoặc đặt server ở một máy thứ ba
(hay region cloud) mà cả hai cùng truy cập.

### Chuẩn bị Unity

1. Mở project bằng Unity và chờ import script.
2. Nếu đây là lần setup đầu tiên (hoặc reference scene đã thay đổi), chạy
   Tools > Fusion > Configure Dedicated Server Entry Points. Tool này cấu hình
   component bằng Unity Editor API; không sửa YAML thủ công.
3. Kiểm tra Photon AppId và Photon region asia.
4. Dừng Play Mode, rồi chạy Build > Build Dedicated Server (Windows 64) từ
   Unity Editor đang mở project. Output phải là
   Builds/DedicatedServer/SurvivorsDedicatedServer.exe.

Không chạy Dedicated Server thủ công. Backend local allocator truyền room code,
port, callback token và ticket secret khi tạo room.

Build client và Dedicated Server giữ nguyên thứ tự scene trong Build Settings.
Điều này bắt buộc vì Fusion đồng bộ scene theo build index.

### Cấu hình local

Script [RunLocalDedicatedServerBackend.ps1](Scripts/RunLocalDedicatedServerBackend.ps1)
tự tìm project root, executable Dedicated Server và truyền cấu hình local vào
tiến trình backend. Vì vậy không cần hard-code ổ đĩa hay tạo file cấu hình để
test theo đường mặc định.

~~~powershell
.\Scripts\RunLocalDedicatedServerBackend.ps1
~~~

Nếu PowerShell chặn script theo Execution Policy, chạy lệnh này chỉ cho lần
thực thi đó; không thay đổi policy của máy:

~~~powershell
powershell -ExecutionPolicy Bypass -File .\Scripts\RunLocalDedicatedServerBackend.ps1
~~~

Cho custom path/port, copy
`Backend/SurvivorJourney.Backend/appsettings.Development.example.json` thành
`appsettings.Development.json` (đã gitignore), rồi điền `LocalServerExecutablePath`.
Environment của script có ưu tiên cao hơn file config, nên không cần sửa file
khi dùng đường mặc định.

Các giá trị local mặc định cần biết:

| Setting | Giá trị |
| --- | --- |
| MaxPlayers | 4 |
| Allocation timeout | 120 giây |
| Fusion startup timeout | 60 giây |
| Empty-room timeout | 300 giây |
| Join-ticket TTL | 300 giây |
| Cleanup interval | 30 giây |
| Giữ room Ended/Failed | 30 phút |

### Chạy backend

Sau khi chạy script, giữ nguyên cửa sổ PowerShell đó. Kiểm tra service ở một
cửa sổ PowerShell khác:

~~~powershell
Invoke-RestMethod http://localhost:5080/health
~~~

Kết quả mong đợi:

~~~json
{"status":"ok"}
~~~

### Chạy hai client

1. Mở client thứ nhất, vào Home, bấm Tạo phòng.
2. Backend trả HTTP 202, sinh code sáu chữ số và tự mở Dedicated Server.
3. Khi backend nhận fusion-ready, creator tự vào room.
4. Mở client thứ hai bằng Unity clone hoặc Development build, không mở editor
   thứ hai trực tiếp trên cùng working directory. Nhập code room rồi Join.
5. Creator/Room Leader được tự động Ready và không có nút Ready. Mỗi thành
   viên còn lại bấm Ready.
6. Khi tất cả thành viên đã Ready, chỉ Room Leader bấm Start để kiểm tra
   trạng thái InGame.
7. Rời hết room để Dedicated Server callback Ended.

Ở cả bước 3 và 4, Fusion log phải cho thấy `started as Client`. Chỉ log của
process `SurvivorsDedicatedServer.exe` mới phải cho thấy `started as Server`.

Kỳ vọng:

~~~text
Allocating
-> ServerStarting
-> FusionStarting
-> Ready
-> InGame
-> Ended
~~~

Giới hạn local:

- Chỉ một local Dedicated Server room cùng lúc vì dùng port 27015 cố định.
- Room local thứ hai bị từ chối cho đến khi process đầu tiên thoát.
- Nếu client/server chạy máy khác, không dùng localhost; đổi backendBaseUrl sang
  URL LAN của backend và bảo đảm server callback được URL đó.
- EndMatch chỉ được gọi khi gameplay authority tích hợp nó; hiện automatic end
  là all-players-left hoặc empty-room timeout.

### Chạy qua LAN

Khi client hoặc Dedicated Server ở máy khác, bind backend vào mọi network
interface và dùng cùng một IP LAN có thể truy cập được từ cả client lẫn server:

~~~powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project Backend\SurvivorJourney.Backend\SurvivorJourney.Backend.csproj --urls http://0.0.0.0:5080
~~~

Sau đó đặt cả GameServer:PublicBackendBaseUrl và RoomApiClient.backendBaseUrl
thành ví dụ http://192.168.1.20:5080. Chỉ dùng HTTP LAN để development; release
phải dùng HTTPS public.

### Lỗi local thường gặp

| Hiện tượng | Cách xử lý |
| --- | --- |
| UI báo không kết nối Room API | Build Dedicated Server trước, chạy `Scripts/RunLocalDedicatedServerBackend.ps1`, rồi kiểm tra `/health`. Không có fallback Host. |
| API trả 502 khi tạo room | Kiểm tra LocalServerExecutablePath, executable tồn tại và backend được phép chạy nó. |
| Room kẹt ServerStarting/FusionStarting | Kiểm tra log Dedicated Server, Photon AppId, region asia, callback URL. |
| Fusion GameNotFound | Server chưa tạo Fusion session hoặc client/server dùng khác Photon region. |
| Client bị từ chối | Kiểm tra ticket, code room, backend đã Ready và OnConnectRequest log. |
| Port đã dùng | Đổi GameServer:LocalServerPort. |
| Unity csproj báo Access denied | Unity đang giữ Temp; compile bằng Unity/Roslyn, không sửa Temp/YAML tay. |

## Kiến trúc product khuyến nghị

~~~text
Player
  -> https://api.ten-game.com
       -> ASP.NET Core API (Azure Container Apps)
       -> MySQL (room/player/audit state)
       -> Redis (lock, ticket replay, distributed rate limit)
       -> Key Vault (secrets)
       -> Application Insights / Log Analytics
  -> PlayFab Multiplayer Servers
       -> Unity Dedicated Server + PlayFab GSDK
       -> Photon Fusion Cloud
~~~

Đặt API/database gần thị trường chính. Cấu hình hiện tại map PlayFab
SoutheastAsia sang Photon asia. Client và Dedicated Server phải dùng cùng
Photon FixedRegion trong cùng một room.

## Công việc source cần hoàn tất trước production

### Authentication và identity

Thay flow display name bằng:

1. Unity đăng nhập PlayFab hoặc OIDC.
2. Unity gửi Authorization: Bearer token.
3. Backend xác thực token và lấy immutable account ID từ claims.
4. API create/join không nhận player ID do body/query tự khai báo.
5. Ticket dùng account ID ổn định, room code, session ID, expiry và nonce/jti.

Thêm quota theo account/IP và idempotency key cho create room.

### Persistent room state

Giữ IRoomRepository và thêm MySQL implementation. Lưu RoomCode,
PlayFabSessionId, creator account ID, status, region, server ID/port, callback
token hash, timestamps, failure reason và concurrency version.

Redis giữ distributed lock RoomCode/SessionId, ticket nonce, rate limit và retry
coordination. Chỉ scale API nhiều replicas sau khi MySQL/Redis hoàn tất.

### Hardening và vận hành

- Add forwarded headers trước HTTPS redirection sau load balancer.
- HSTS, HTTPS only, request-size limit, CORS allow-list cho WebGL.
- Structured log theo RoomCode/SessionId; không log token/secret.
- Readiness health check MySQL/Redis/dependency.
- Worker reconcile PlayFab allocation/callback timeout.
- Alert cho Ready timeout, allocation failure, room/server treo và chi phí MPS.
- Gọi DedicatedServerBootstrap.EndMatch từ authoritative game-end logic.

### CI/CD

- Tạo Dockerfile backend.
- CI build/test backend, scan secret, build image, push registry.
- Deploy staging revision, smoke test, rồi promote production.
- Code hiện hỗ trợ pinned BuildId. Có thể thêm Build Alias sau để rollout
  Dedicated Server version an toàn hơn.
- Chuẩn bị rollback cho API revision và PlayFab build.

## Setup cloud production

Khuyến nghị Azure:

1. Resource Group ở Southeast Asia.
2. Azure Container Registry, Container Apps Environment, Container App API.
3. Azure Database for MySQL Flexible Server, Redis, Key Vault,
   Application Insights/Log Analytics.
4. Domain ví dụ api.ten-game.com, DNS và TLS certificate bind vào Container App.
5. Chỉ public HTTP ingress của API; database/Redis dùng private network hoặc
   firewall allow-list.
6. Secret chỉ nằm Key Vault/Container App secrets, không nằm Docker image,
   source hay Unity.

Container App tự chạy backend sau deployment. Không dùng dotnet run trên PC
cá nhân để vận hành public production.

### Environment variables production

Sau khi persistence/auth được thêm:

~~~text
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://+:8080

PlayFab__TitleId=<title-id>
PlayFab__BuildId=<build-id>

GameServer__HostingMode=PlayFab
GameServer__PublicBackendBaseUrl=https://api.ten-game.com
GameServer__DefaultPlayFabRegion=SoutheastAsia
GameServer__PhotonRegionByPlayFabRegion__SoutheastAsia=asia

PLAYFAB_SECRET_KEY=<secret-store-reference>
ROOM_JOIN_TICKET_SECRET=<secret-store-reference>
ConnectionStrings__GameDb=<secret-store-reference>
ConnectionStrings__Redis=<secret-store-reference>
~~~

Hai connection string cuối chỉ dùng sau khi persistence/distributed services đã
được triển khai. Không giả vờ production bằng InMemory repository.

## Setup PlayFab Multiplayer Servers

1. Bật Multiplayer Servers, billing và core quota cho title.
2. Import PlayFab Unity GSDK.
3. Dùng Build > Build Dedicated Server for PlayFab (Windows 64). Define
   ENABLE_PLAYFABSERVER_API chỉ dành cho Dedicated Server build.
4. Nén toàn bộ output server ở root ZIP: executable, thư mục _Data và DLL phụ
   thuộc; không nén thêm thư mục cha.
5. Trong Game Manager, tạo Windows build, upload ZIP, khai báo UDP port
   gamePort, chọn SoutheastAsia, đặt standby/minimum và maximum instances.
6. Start command chỉ chạy executable headless; không truyền room code, port
   public hay callback token qua command.
7. Chờ build Deployed và standby server healthy.

Lifecyle GSDK đã có trong code:

~~~text
Start()
-> ReadyForPlayers()
-> OnServerActive
-> đọc SessionCookie + port GSDK
-> Start Fusion Server
-> callback fusion-ready
~~~

Không dùng wrapper sample cho production. Server lấy dynamic port từ PlayFab
GSDK; không hard-code public endpoint.

Nguồn chính thức:

- [PlayFab Unity GSDK](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/servers/mps-unity)
- [PlayFab lifecycle](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/servers/integrating-game-servers-with-gsdk)
- [Deploy bằng Game Manager](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/servers/deploy-using-game-manager)
- [RequestMultiplayerServer](https://learn.microsoft.com/en-us/rest/api/playfab/multiplayer/multiplayer-server/request-multiplayer-server)

## Photon và retail client

### Photon

- Dùng Photon AppId production; server/client dùng cùng AppId.
- Allowlist Photon region asia.
- Mapping PlayFab SoutheastAsia -> Photon asia phải khớp backend config.

### Unity retail client

Trước khi build Android/Windows/WebGL release:

1. Chọn Network Root và bảo đảm có RoomApiClient.
2. Đặt RoomApiClient.backendBaseUrl thành:

~~~text
https://api.ten-game.com
~~~

3. Không để http://localhost:5080 trong build retail.
4. Không include title secret, callback token hoặc ticket signing secret trong
   client.
5. Kiểm tra app version, crash reporting, privacy policy và store signing.

## Product thật chạy như thế nào

Sau khi deploy, không ai chạy Dedicated Server thủ công:

1. CI/CD publish backend revision; Container App tự chạy API.
2. PlayFab giữ số Dedicated Server standby đã cấu hình.
3. Player mở retail client và đăng nhập.
4. Player bấm Create Room.
5. Backend lưu room bền vững, gọi RequestMultiplayerServer.
6. PlayFab kích hoạt GSDK instance.
7. Dedicated Server chỉ mở Fusion sau OnServerActive.
8. Server callback backend Ready.
9. Creator tự join; người khác nhập code và nhận ticket sau xác thực.
10. Game-end authority gọi EndMatch; server callback Ended; PlayFab thu hồi
    instance theo lifecycle.

## Go-live checklist

- [ ] Authentication server-side hoàn tất.
- [ ] MySQL repository, migration và backup hoàn tất.
- [ ] Redis lock/rate-limit/ticket replay guard hoàn tất.
- [ ] API HTTPS domain, TLS, forwarded headers, HSTS, secret store hoàn tất.
- [ ] Game-end gọi DedicatedServerBootstrap.EndMatch.
- [ ] PlayFab build Deployed, gamePort, standby, quota và billing đã kiểm tra.
- [ ] Photon AppId production/allow-list/CCU plan đã cấu hình.
- [ ] Backend logs, metrics, alert và rollback runbook hoạt động.
- [ ] Retail client trỏ API HTTPS, không trỏ localhost.
- [ ] Create/join/failure/timeout/API restart/server shutdown được kiểm tra
  trên staging trước khi public production.

## Không làm

- Không chạy retail game dưới GameMode.Host hoặc Shared.
- Không nhúng PlayFab title secret vào Unity.
- Không cấu hình backend mà thiếu `ConnectionStrings__Rooms` cho MySQL.
- Không hard-code PlayFab server port/IP.
- Không sửa YAML scene/prefab bằng tay cho network setup.
- Không mở API vô danh rồi tin player ID do client gửi.
