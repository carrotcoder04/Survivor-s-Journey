[CmdletBinding()]
param(
    [ValidateRange(1, 65535)]
    [int]$ServerPort = 27015,

    [ValidatePattern('^https?://')]
    [string]$BackendUrl = "http://localhost:5080",

    [string]$BuildArtifactsDirectory = (Join-Path ([System.IO.Path]::GetTempPath()) "SurvivorJourney-Backend")
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
$backendProject = Join-Path $projectRoot "Backend\SurvivorJourney.Backend\SurvivorJourney.Backend.csproj"
$serverExecutable = Join-Path $projectRoot "Builds\DedicatedServer\SurvivorsDedicatedServer.exe"

if (-not (Test-Path -LiteralPath $backendProject -PathType Leaf))
{
    throw "Backend project was not found: $backendProject"
}

if (-not (Test-Path -LiteralPath $serverExecutable -PathType Leaf))
{
    throw "Dedicated Server build was not found. Run Build > Build Dedicated Server (Windows 64) first. Expected: $serverExecutable"
}

$normalizedBackendUrl = $BackendUrl.TrimEnd("/")
New-Item -ItemType Directory -Path $BuildArtifactsDirectory -Force | Out-Null

$environmentKeys = @(
    "ASPNETCORE_ENVIRONMENT",
    "GameServer__HostingMode",
    "GameServer__PublicBackendBaseUrl",
    "GameServer__LocalServerExecutablePath",
    "GameServer__LocalServerPort"
)
$previousEnvironment = @{}
foreach ($environmentKey in $environmentKeys)
{
    $previousEnvironment[$environmentKey] = [Environment]::GetEnvironmentVariable($environmentKey, "Process")
}

try
{
    $env:ASPNETCORE_ENVIRONMENT = "Development"
    $env:GameServer__HostingMode = "Local"
    $env:GameServer__PublicBackendBaseUrl = $normalizedBackendUrl
    $env:GameServer__LocalServerExecutablePath = $serverExecutable
    $env:GameServer__LocalServerPort = $ServerPort.ToString()

    Write-Host "Starting local Room API at $normalizedBackendUrl"
    Write-Host "Dedicated Server executable: $serverExecutable"
    & dotnet run --project $backendProject `
        --artifacts-path $BuildArtifactsDirectory `
        --urls $normalizedBackendUrl
    if ($LASTEXITCODE -ne 0)
    {
        throw "Room API stopped with exit code $LASTEXITCODE."
    }
}
finally
{
    foreach ($environmentKey in $environmentKeys)
    {
        [Environment]::SetEnvironmentVariable(
            $environmentKey,
            $previousEnvironment[$environmentKey],
            "Process")
    }
}
