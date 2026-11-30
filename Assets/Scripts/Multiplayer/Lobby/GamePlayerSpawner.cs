using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Spawns one NetworkObject character per occupied lobby slot in GameScene.
    /// The prefab is chosen by the player's class from a shared PlayerPrefabCatalog asset, and the backend's
    /// combat stats are written into PlayerServerStats before the object spawns.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GamePlayerSpawner : NetworkBehaviour
    {
        [Tooltip("Prefab nhân vật theo hệ (Assets/GameData/Players/PlayerPrefabCatalog), dùng chung giữa các scene.")]
        [SerializeField] private PlayerPrefabCatalog prefabCatalog;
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
                bool disconnected = player.IsDisconnected;
                if ((!disconnected && Runner.GetPlayerObject(player.PlayerRef) != null)
                    || PlayerProgression.FindByCharacterId(player.CharacterId) != null)
                {
                    resolvedPlayers++;
                    continue;
                }

                // A player who dropped during the loading screen still gets a character, waiting for them to rejoin.
                Vector3 spawnPosition = GetSpawnPosition(slotIndex);
                int characterId = player.CharacterId;
                NetworkObject spawnedObject = Runner.Spawn(
                    prefabCatalog.Get(player.CharacterClass),
                    spawnPosition,
                    Quaternion.identity,
                    disconnected ? PlayerRef.None : player.PlayerRef,
                    (runner, obj) =>
                    {
                        PrepareOwner(obj, characterId, disconnected);
                        ApplyServerStats(obj, characterId);
                    });

                if (spawnedObject == null)
                {
                    error = $"Fusion failed to spawn player object for {player.PlayerRef}.";
                    return false;
                }

                if (!disconnected)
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

        /// <summary>Tags the character with its backend owner so it can be handed back after a reconnect.</summary>
        private static void PrepareOwner(NetworkObject obj, int characterId, bool disconnected)
        {
            PlayerProgression progression = obj.GetComponentInChildren<PlayerProgression>(true);
            if (progression == null)
                return;

            progression.ServerCharacterId = characterId;
            progression.IsDisconnected = disconnected;
        }

        /// <summary>
        /// Writes the backend's combat stats (base + equipment) before the object spawns, so every peer applies them
        /// in Spawned(). Without stats (backend error, local test) the character keeps the prefab's stats.
        /// </summary>
        private static void ApplyServerStats(NetworkObject obj, int characterId)
        {
            var bootstrap = DedicatedServerBootstrap.Active;
            if (bootstrap == null || !bootstrap.TryGetCombatSnapshot(characterId, out var snapshot))
            {
                Debug.LogWarning($"[SPAWN] No backend stats for character {characterId}; using prefab stats.");
                return;
            }

            var serverStats = obj.GetComponent<PlayerServerStats>();
            if (serverStats == null)
            {
                Debug.LogWarning($"[SPAWN] {obj.name} has no PlayerServerStats; backend stats are not applied.", obj);
                return;
            }

            serverStats.ServerApply(snapshot.Stats);

            // Potions come from the real bag.
            var potions = obj.GetComponentInChildren<PlayerPotions>(true);
            if (potions != null && snapshot.Consumables != null)
                potions.ServerSetStock(System.Linq.Enumerable.Select(snapshot.Consumables, x => ((int)x.TemplateId, x.Quantity)));
        }

        public bool ValidateConfiguration(out string error)
        {
            if (prefabCatalog == null)
            {
                error = "Prefab Catalog is not assigned on GamePlayerSpawner.";
                return false;
            }

            if (!prefabCatalog.Validate(out error))
                return false;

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
