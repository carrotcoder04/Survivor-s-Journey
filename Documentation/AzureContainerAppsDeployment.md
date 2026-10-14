> **⚠️ LỖI THỜI (cập nhật 2026-10-14).** Tài liệu này mô tả kiến trúc cũ (PlayFab auth, PlayFab Multiplayer
> Servers, MySQL, deploy Azure Container Apps). Kiến trúc hiện tại **không** dùng các thành phần đó: backend
> chạy local, `InMemoryRoomRepository`, `LocalGameServerAllocator` (1 phòng/lúc), định danh `X-Player-Id`
> chỉ dùng cho prototype. Không làm theo tài liệu này cho tới khi có quyết định hosting production.
> Xem [ProjectStatus.md](ProjectStatus.md).

# Azure Container Apps deployment contract

The Room API image is built from `Backend/SurvivorJourney.Backend/Dockerfile`.
The image listens on port `8080`; configure Azure Container Apps ingress with
target port `8080`, external ingress enabled, and HTTPS-only access at the edge.

## Required non-secret environment variables

Set these on the Container App. Do not store them in `appsettings.json`.

```text
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://+:8080
ReverseProxy__TrustForwardedHeaders=true

PlayFab__TitleId=<PlayFab development title id>
PlayFab__BuildId=<deployed PlayFab server build id>

GameServer__HostingMode=PlayFab
GameServer__PublicBackendBaseUrl=https://<container-app-fqdn-or-custom-domain>
GameServer__DefaultPlayFabRegion=SoutheastAsia
GameServer__PhotonRegionByPlayFabRegion__SoutheastAsia=asia
```

`PublicBackendBaseUrl` must be the final public HTTPS origin. Changing it later
requires updating the Container App revision before server callbacks can work.

## Required Key Vault-backed Container App secrets

Create these as Container App secrets from the named Key Vault secrets. Map them
to environment variables; do not put their values in the image or source tree.

```text
PLAYFAB_SECRET_KEY        <- Key Vault secret: playfab-secret-key
ROOM_JOIN_TICKET_SECRET   <- Key Vault secret: room-join-ticket-secret
ConnectionStrings__Rooms  <- Key Vault secret: mysql-rooms-connection-string
```

The Container App managed identity needs the `Key Vault Secrets User` role on
the vault. The human deployment account needs `Key Vault Secrets Officer` only
while initially creating or rotating secrets; remove that role after setup if
the account does not need to manage secret values.

## Health endpoints

- `/health/live` checks whether the API process is running.
- `/health/ready` and `/health` also require MySQL connectivity.

Use `/health/live` for initial Container App liveness. Switch readiness traffic
to `/health/ready` only after MySQL has been created and EF migrations applied.
