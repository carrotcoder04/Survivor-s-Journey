using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Spawns one NetworkObject character per occupied lobby slot in GameScene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GamePlayerSpawner : NetworkBehaviour
    {
        [SerializeField] private NetworkObject playerPrefab;
        [SerializeField] private Transform[] spawnPoints = new Transform[LobbyManager.MaxPlayers];
        [SerializeField] private Vector3[] fallbackSpawnOffsets =
        {
            new Vector3(-2f, 0f, 0f),
            new Vector3(0f, 0f, 0f),
            new Vector3(2f, 0f, 0f),
            new Vector3(4f, 0f, 0f)
        };

        private bool _playersSpawned;

        public bool IsReady { get; private set; }
        public string ReadinessError { get; private set; }

        public override void Spawned()
        {
            IsReady = ValidateConfiguration(out string error);
            ReadinessError = error;
            if (!IsReady)
            {
                Debug.LogError($"[Spawn] {error}", this);
                FusionLauncher.Active?.ReportGameplayDependencyFailure(this, error);
                return;
            }

            FusionLauncher.Active?.RegisterGameplaySpawner(this);
        }

        public bool SpawnPlayers(LobbyManager lobbyManager)
        {
            return SpawnPlayers(lobbyManager, out _);
        }

        public bool SpawnPlayers(LobbyManager lobbyManager, out string error)
        {
            if (!HasStateAuthority)
            {
                error = "GamePlayerSpawner does not have StateAuthority.";
                return false;
            }

            if (Runner == null || !Runner.IsServer)
            {
                error = "GamePlayerSpawner has no running dedicated server runner.";
                return false;
            }

            if (lobbyManager == null)
            {
                error = "LobbyManager is not available when player spawning starts.";
                return false;
            }

            if (_playersSpawned)
            {
                error = string.Empty;
                return true;
            }

            if (!lobbyManager.GameStarted)
            {
                error = "LobbyManager has not marked the match as started.";
                return false;
            }

            if (!IsReady && !ValidateConfiguration(out string configurationError))
            {
                ReadinessError = configurationError;
                error = configurationError;
                return false;
            }

            IsReady = true;

            int occupiedPlayers = 0;
            int resolvedPlayers = 0;

            for (int slotIndex = 0; slotIndex < LobbyManager.MaxPlayers; slotIndex++)
            {
                if (!lobbyManager.TryGetPlayer(slotIndex, out LobbyPlayerData player))
                    continue;

                occupiedPlayers++;
                if (Runner.GetPlayerObject(player.PlayerRef) != null)
                {
                    resolvedPlayers++;
                    continue;
                }

                Vector3 spawnPosition = GetSpawnPosition(slotIndex);
                NetworkObject spawnedObject = Runner.Spawn(
                    playerPrefab,
                    spawnPosition,
                    Quaternion.identity,
                    player.PlayerRef);

                if (spawnedObject == null)
                {
                    error = $"Fusion failed to spawn player object for {player.PlayerRef}.";
                    return false;
                }

                Runner.SetPlayerObject(player.PlayerRef, spawnedObject);
                resolvedPlayers++;
                Debug.Log($"[SPAWN] Player {player.PlayerRef} spawned at slot {slotIndex}.");
            }

            if (occupiedPlayers == 0)
            {
                error = "Lobby has no occupied player slots.";
                return false;
            }

            if (resolvedPlayers != occupiedPlayers)
            {
                error = $"Only {resolvedPlayers}/{occupiedPlayers} player objects were created.";
                return false;
            }

            _playersSpawned = true;
            Debug.Log($"[SPAWN] Completed player spawning: {resolvedPlayers}/{occupiedPlayers}.");
            error = string.Empty;
            return true;
        }

        public bool ValidateConfiguration(out string error)
        {
            if (playerPrefab == null)
            {
                error = "Player prefab is not assigned on GamePlayerSpawner.";
                return false;
            }

            if (playerPrefab.GetComponent<NetworkObject>() == null)
            {
                error = "Assigned player prefab does not contain a NetworkObject.";
                return false;
            }

            if ((spawnPoints == null || spawnPoints.Length < LobbyManager.MaxPlayers)
                && (fallbackSpawnOffsets == null || fallbackSpawnOffsets.Length < LobbyManager.MaxPlayers))
            {
                error = $"Configure {LobbyManager.MaxPlayers} spawn points or fallback spawn offsets.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private Vector3 GetSpawnPosition(int slotIndex)
        {
            if (spawnPoints != null
                && slotIndex >= 0
                && slotIndex < spawnPoints.Length
                && spawnPoints[slotIndex] != null)
            {
                return spawnPoints[slotIndex].position;
            }

            if (fallbackSpawnOffsets != null
                && slotIndex >= 0
                && slotIndex < fallbackSpawnOffsets.Length)
            {
                return transform.position + fallbackSpawnOffsets[slotIndex];
            }

            return transform.position;
        }
    }
}
