# Backend MySQL setup

The room backend uses MySQL as its durable control-plane store. It persists
room, room-player membership, server-allocation, and match-summary metadata.
It does not persist Fusion ticks, transforms, combat state, or any other live
gameplay state. The Unity Dedicated Server remains authoritative for a match.

## Prerequisites

- .NET SDK 10.0.400 or compatible.
- MySQL Server 8.0 or newer.
- A built `Builds/DedicatedServer/SurvivorsDedicatedServer.exe` for the local
  allocator flow.

## Start MySQL locally

If Docker Desktop is installed, run this once from PowerShell. The named volume
keeps database data across container restarts.

```powershell
docker run --name survivorjourney-mysql `
  --env MYSQL_DATABASE=survivorjourney `
  --env MYSQL_USER=survivorjourney `
  --env MYSQL_PASSWORD=change-me-local `
  --env MYSQL_ROOT_PASSWORD=change-me-root `
  --publish 3306:3306 `
  --volume survivorjourney-mysql:/var/lib/mysql `
  --detach mysql:8.4
```

For subsequent sessions use `docker start survivorjourney-mysql`.

## Configure the backend

Copy the example only when there is no existing local configuration:

```powershell
Copy-Item Backend/SurvivorJourney.Backend/appsettings.Development.example.json `
  Backend/SurvivorJourney.Backend/appsettings.Development.json
```

Set `GameServer:LocalServerExecutablePath` in that untracked file. The example
includes a pooled MySQL connection string. For CI, staging and production, use
the `ConnectionStrings__Rooms` environment variable instead. Before creating a
room, complete [player authentication setup](PlayerAuthenticationSetup.md) for
`PlayFab__TitleId`, `PLAYFAB_SECRET_KEY`, and the join-ticket signing secret.

The connection string must keep `Pooling=true`. Size `MaximumPoolSize` for the
API replica and database connection limits; do not share credentials through a
Unity build or commit a production password.

## Apply migrations

Migrations are explicit. The backend never calls `EnsureCreated()` or applies
schema changes during normal startup.

```powershell
dotnet tool install --global dotnet-ef --version 10.0.12
dotnet ef database update `
  --project Backend/SurvivorJourney.Backend/SurvivorJourney.Backend.csproj `
  --startup-project Backend/SurvivorJourney.Backend/SurvivorJourney.Backend.csproj
```

Create later migrations after changing `RoomDbContext`:

```powershell
dotnet ef migrations add <MeaningfulName> `
  --project Backend/SurvivorJourney.Backend/SurvivorJourney.Backend.csproj `
  --startup-project Backend/SurvivorJourney.Backend/SurvivorJourney.Backend.csproj `
  --output-dir Infrastructure/Persistence/Migrations
```

Review generated migrations before applying them outside local development.

This is a fresh MySQL migration history. It does not copy an existing database
automatically. Back up old control-plane records and perform an explicitly
planned data migration only if they must be retained.

## Run and verify

```powershell
dotnet run --project Backend/SurvivorJourney.Backend/SurvivorJourney.Backend.csproj
Invoke-RestMethod http://localhost:5080/health/ready
```

`GET /health/ready` succeeds only when MySQL is reachable. `GET /health/live`
checks only that the service process is running. `GET /health` remains an alias
for readiness. Room-status polling is limited to 60 requests per minute per
source IP, so Unity must use bounded polling/backoff, never a frame-by-frame
request loop.

Then set `RoomApiClient.backendBaseUrl` in the Unity Network Root to
`http://localhost:5080`, build the Dedicated Server, run
`Scripts/RunLocalDedicatedServerBackend.ps1`, and connect two client builds or
one client build plus one ParrelSync clone. Two clients alone cannot validate
the Dedicated Server topology.

## Production configuration

Set these through a secret manager or deployment environment, never Unity:

- `ConnectionStrings__Rooms`
- `ROOM_JOIN_TICKET_SECRET`
- `PLAYFAB_SECRET_KEY`
- PlayFab TitleId and BuildId
- public HTTPS backend URL

MySQL is required in every environment; there is no in-memory room repository
fallback. This prevents a restart from silently losing durable room, allocation,
or match-control state.
