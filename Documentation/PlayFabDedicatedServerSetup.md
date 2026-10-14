# Fusion Dedicated Server + PlayFab MPS

Luồng multiplayer của project sau khi tích hợp:

~~~text
Unity Client
  -> ASP.NET Core Room API
  -> PlayFab Multiplayer Servers (hoặc Local allocator)
  -> Unity Dedicated Server headless
  -> Photon Cloud / Fusion
  -> Unity Client
~~~

Unity client luôn chạy Fusion bằng GameMode.Client. Client không tạo Host,
Shared room, hay Photon room. Backend tạo mã phòng, yêu cầu server, theo dõi
trạng thái và cấp vé vào phòng. Dedicated server chỉ mở Fusion khi PlayFab
kích hoạt instance hoặc local allocator truyền đủ metadata.

## Thành phần đã tích hợp

- Backend/SurvivorJourney.Backend: ASP.NET Core Room API và state machine
  Allocating -> ServerStarting -> FusionStarting -> Ready -> InGame -> Ended
  hoặc Failed. Repository hiện là memory, đã tách qua IRoomRepository.
- Assets/Scripts/Network/Photon/RoomApiClient.cs: Unity REST client.
- Assets/Scripts/Network/Photon/DedicatedServerBootstrap.cs: khởi động local
  hoặc lifecycle PlayFab GSDK, callback backend, timeout phòng trống.
- Assets/Scripts/Network/Photon/ServerConnectionTicketValidator.cs: xác thực
  admission ticket trước khi Fusion chấp nhận client.
- Assets/Scripts/Gameplay/HomeController.cs: creator poll rồi auto-join khi
  phòng Ready; nhập code join cũng luôn hỏi backend trước.

Không đưa PLAYFAB_SECRET_KEY, callback token, hay ticket secret vào Unity
client, prefab, scene hoặc source control.

## Yêu cầu máy phát triển

Backend hiện target net10.0 (một LTS/stable-compatible runtime theo project
hiện tại), vì vậy cài .NET 10 SDK trước khi chạy lệnh dotnet. Unity project
đang dùng Unity 2022.3.50f1 và Fusion 2.1.3. Khi dùng PlayFab, import Unity
GSDK trước khi tạo PlayFab dedicated-server build.

## A. Test local: creator tự vào phòng

### 1. Chuẩn bị Unity

1. Mở project trong Unity và chờ import scripts mới.
2. Nếu đây là lần setup đầu tiên (hoặc reference scene đã thay đổi), chạy
   Tools > Fusion > Configure Dedicated Server Entry Points. Tool này cấu hình
   component qua Unity Editor API, không sửa YAML scene tay.
3. Kiểm tra Photon AppId đã cấu hình và region asia dùng được cho app.
4. Dừng Play Mode, chạy Build > Build Dedicated Server (Windows 64) từ Unity
   Editor đang mở project. Output là
   Builds/DedicatedServer/SurvivorsDedicatedServer.exe.

Không tự chạy file dedicated server để tạo phòng. Backend sẽ mở executable sau
khi API tạo phòng thành công. Build client và Dedicated Server phải giữ nguyên
thứ tự enabled scene trong Build Settings vì Fusion đồng bộ scene theo index.

### 2. Cấu hình backend local

Tại root project, chạy script portable dưới đây. Nó tự tìm Dedicated Server
build và đặt môi trường local chỉ cho tiến trình backend:

~~~powershell
.\Scripts\RunLocalDedicatedServerBackend.ps1
~~~

Nếu cần custom path/port, copy
`Backend/SurvivorJourney.Backend/appsettings.Development.example.json` thành
`appsettings.Development.json` (đã gitignore), rồi điền
`LocalServerExecutablePath`. Script có priority cao hơn file config.

Nếu policy chặn script, dùng lệnh chỉ áp dụng cho lần chạy đó:

~~~powershell
powershell -ExecutionPolicy Bypass -File .\Scripts\RunLocalDedicatedServerBackend.ps1
~~~

RoomApiClient mặc định gọi http://localhost:5080. Nếu client hoặc dedicated
server chạy máy khác, đặt backendBaseUrl của RoomApiClient thành URL LAN/HTTPS
của backend và bảo đảm máy server gọi ngược được URL đó.

Local allocator dùng một port cố định (27015 mặc định), vì vậy chỉ test một
phòng local cùng lúc. Backend từ chối room local thứ hai cho đến khi process
đầu tiên thoát. Đổi LocalServerPort nếu port đang được dùng.

### 3. Smoke test local

1. Chạy backend bằng lệnh trên.
2. Mở Unity client, bấm Tạo phòng.
3. Backend trả HTTP 202, sinh code 6 chữ số và mở dedicated server.
4. Trạng thái chuyển ServerStarting, FusionStarting, rồi Ready.
5. Creator tự nhận ticket từ backend và join bằng Fusion Client.
6. Client thứ hai nhập code 6 chữ số. Backend chỉ cấp ticket nếu room Ready.
7. Có người vào thì server báo InGame; sau khi tất cả rời hoặc hết thời gian
   phòng trống, server báo Ended.

Endpoint liveness: GET http://localhost:5080/health.

## B. Cấu hình PlayFab Multiplayer Servers

### 1. Import PlayFab GSDK vào Unity server project

Tải Unity GSDK theo hướng dẫn chính chủ PlayFab và import vào project. Code
GSDK được bọc bằng define ENABLE_PLAYFABSERVER_API để client build không phụ
thuộc GSDK. Sau khi import, dùng riêng menu:

~~~text
Build > Build Dedicated Server for PlayFab (Windows 64)
~~~

Menu này build headless server với define GSDK. Không bật define đó toàn cục
cho build client.

DedicatedServerBootstrap đăng ký callbacks, gọi Start() rồi ReadyForPlayers(),
và chỉ mở Fusion khi nhận OnServerActive. Port game lấy từ GSDK, không
hard-code public endpoint.

### 2. Tạo PlayFab build

Trong PlayFab Game Manager:

1. Bật Multiplayer Servers cho title và cấu hình quota/billing.
2. Tạo build Windows x64, upload toàn bộ output build dedicated server.
3. Khai báo UDP port tên gamePort. Tên này phải khớp playFabPortName của
   DedicatedServerBootstrap (mặc định gamePort).
4. Chọn region SoutheastAsia, đặt standby server phù hợp, rồi lấy Title ID và
   Build ID.
5. Start command chỉ chạy executable headless. Không truyền room code hay port
   cố định: PlayFab gửi metadata qua Session Cookie và port qua GSDK config.

Tài liệu chính thức: [Unity GSDK](https://learn.microsoft.com/en-us/gaming/playfab/multiplayer/servers/mps-unity),
[GSDK lifecycle](https://learn.microsoft.com/en-us/gaming/playfab/multiplayer/servers/integrating-game-servers-with-gsdk),
và [Fusion dedicated-server overview](https://doc.photonengine.com/fusion/current/manual/networking/dedicated-server).

### 3. Cấu hình backend production

Trên máy chạy backend, đặt secret bằng environment variables hoặc secret store;
không ghi secret vào appsettings.json:

~~~powershell
$env:ASPNETCORE_ENVIRONMENT = "Production"
$env:PLAYFAB_SECRET_KEY = "<PlayFab-title-secret-key>"
$env:ROOM_JOIN_TICKET_SECRET = "<random-base64-secret-at-least-32-bytes>"
dotnet run --project Backend\SurvivorJourney.Backend\SurvivorJourney.Backend.csproj --urls https://0.0.0.0:5080
~~~

Trong configuration production (environment variables, secret store, hoặc file
không commit), đặt tối thiểu:

~~~json
{
  "PlayFab": {
    "TitleId": "YOUR_TITLE_ID",
    "BuildId": "YOUR_BUILD_ID"
  },
  "GameServer": {
    "HostingMode": "PlayFab",
    "PublicBackendBaseUrl": "https://api.example.com",
    "DefaultPlayFabRegion": "SoutheastAsia",
    "PhotonRegionByPlayFabRegion": {
      "SoutheastAsia": "asia"
    }
  }
}
~~~

PublicBackendBaseUrl phải là public HTTPS URL mà server PlayFab gọi callback
được. Production nên đặt ASP.NET Core sau reverse proxy có TLS hợp lệ. Không
dùng localhost trong chế độ PlayFab.

Mỗi allocation chỉ yêu cầu một PlayFab region. Session Cookie được tạo trước
khi PlayFab trả về allocation, nên không thể đổi Photon FixedRegion an toàn
nếu PlayFab fallback sang region map tới Photon region khác. Chỉ bật/cho phép
fallback khi mọi region fallback đều map tới đúng cùng Photon region; nếu
không backend sẽ đánh dấu allocation Failed thay vì để client/server vào hai
region Fusion khác nhau.

Backend dùng title entity token để gọi
[RequestMultiplayerServer](https://learn.microsoft.com/en-us/rest/api/playfab/multiplayer/multiplayer-server/request-multiplayer-server),
và chỉ lấy token đó bằng title secret trên backend qua
[GetEntityToken](https://learn.microsoft.com/en-us/rest/api/playfab/authentication/authentication/get-entity-token).

## C. Checklist trước phát hành

- Backend có HTTPS public, health check, log tập trung và secret store.
- Photon AppId server/client giống nhau; mapping PlayFab region -> Photon
  FixedRegion hợp lệ. Xem [Fusion regions](https://doc.photonengine.com/fusion/current/manual/connection-and-matchmaking/regions).
- PlayFab build có GSDK, UDP gamePort, start command và standby instances.
- Test creator auto-join, code đúng/sai, allocation fail, Fusion start fail,
  client rời hết và timeout phòng trống.
- Room state đã được lưu bền vững trong MySQL. Redis hoặc distributed lock vẫn
  cần trước khi scale nhiều backend instance để điều phối room code, ticket và
  rate limit giữa các replica.

## D. Chẩn đoán nhanh

| Hiện tượng | Cần kiểm tra |
| --- | --- |
| API trả 502 khi tạo local | LocalServerExecutablePath đúng file build và backend được phép chạy file đó. |
| Mãi ở ServerStarting/FusionStarting | Log dedicated server, callback URL reachable, Photon AppId/region. |
| Fusion GameNotFound | Server chưa tạo Fusion session, callback fusion-ready chưa xong, code/region sai. |
| Build PlayFab lỗi namespace GSDK | Import Unity GSDK rồi dùng menu build PlayFab; không bật define cho client. |
| Client không join được | Backend chỉ cấp ticket khi Ready; kiểm tra code, ticket expiry, region, server log OnConnectRequest. |

## E. Giới hạn cần biết

- Local mode là tool test, không thay thế MPS/hosting production.
- Ticket signing secret phải cố định trong production; đổi secret sẽ làm ticket
  đang cấp hết hiệu lực.
- Mỗi ticket được ký cùng RoomCode, PlayFab SessionId, playerId và expiry; vé
  của room cũ không hợp lệ nếu cùng code được cấp lại cho room mới.
- Session Cookie chỉ mang metadata ngắn gọn; không đặt player profile hay dữ
  liệu game lớn vào đó.
