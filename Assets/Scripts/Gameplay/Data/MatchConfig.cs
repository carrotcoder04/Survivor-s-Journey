using System;
using System.Collections.Generic;
using Fusion;
using Gameplay.Progression;
using Network.Photon;
using UnityEngine;

namespace Gameplay.Data
{
    [Serializable]
    public sealed class WaveSpawnEntry
    {
        public EnemyDefinition enemy;
        [Min(0)] public int count = 1;
    }

    [Serializable]
    public sealed class WaveDefinition
    {
        public WaveKind kind = WaveKind.Normal;
        public List<WaveSpawnEntry> spawns = new List<WaveSpawnEntry>();
        [Min(0.05f)] public float spawnInterval = 0.6f;
        [Min(0.1f)] public float healthMultiplier = 1f;
        [Min(0.1f)] public float damageMultiplier = 1f;
        [Min(0)] public int completionExperience = 20;
    }

    /// <summary>
    /// All tuning for one co-op run (20 waves). Numbers created by the setup tool are temporary
    /// placeholders and are labelled as such; designers own the final values.
    /// </summary>
    [CreateAssetMenu(fileName = "MatchConfig", menuName = "Gameplay/Match/Match Config")]
    public sealed class MatchConfig : ScriptableObject
    {
        [Header("Waves")]
        [SerializeField] private List<WaveDefinition> waves = new List<WaveDefinition>();
        [Tooltip("Every EnemyDefinition used by waves. Its index is what the network replicates.")]
        [SerializeField] private List<EnemyDefinition> enemyCatalog = new List<EnemyDefinition>();
        [SerializeField, Min(0f)] private float firstWaveDelaySeconds = 3f;
        [SerializeField, Min(0f)] private float intermissionSeconds = 5f;
        [SerializeField, Min(1)] private int maxAliveEnemies = 40;
        [SerializeField, Min(0.1f)] private float spawnRadiusMin = 2.8f;
        [SerializeField, Min(0.1f)] private float spawnRadiusMax = 3.4f;

        [Header("Team progression")]
        [SerializeField] private TeamExperienceCurve experienceCurve = new TeamExperienceCurve(50, 1.3f, 20);
        [SerializeField] private SkillUnlockSchedule skillSchedule = SkillUnlockSchedule.Default;
        [Tooltip("Passives offered (3 at a time) every time the team levels up.")]
        [SerializeField] private PassiveCatalog passiveCatalog;
        [Tooltip("Which real item every run reward (kind + tier) becomes: result screen icons and the end report.")]
        [SerializeField] private RunRewardItemMap rewardItemMap;

        [Header("Players")]
        [Tooltip("Không dùng trong chế độ giữ trụ (có DefenseCore): người chết hồi sau Respawn Seconds.")]
        [SerializeField] private bool reviveDeadPlayersBetweenWaves = true;
        [SerializeField, Range(0.05f, 1f)] private float reviveHealthFraction = 0.5f;

        [Header("Defend core (temporary balancing values)")]
        [SerializeField, Min(0f)] private float respawnSeconds = 5f;
        [Tooltip("Distance from the core to each of the four enemy gates. Bigger than the map = gate sits at the map edge.")]
        [SerializeField, Min(0.5f)] private float gateDistance = 20f;
        [Tooltip("Random spread around a gate point where enemies appear.")]
        [SerializeField, Min(0f)] private float gateSpread = 0.3f;
        [Tooltip("After respawning next to the core, enemies ignore the player for this long.")]
        [SerializeField, Min(0f)] private float respawnProtectionSeconds = 3f;

        [Header("Potions (brought from the bag: the backend sends the counts, used ones are taken off after the match)")]
        [Tooltip("Bag items usable as potions in a match, with what one restores. Order = priority when several fit.")]
        [SerializeField] private PotionItem[] potionItems =
        {
            new PotionItem { itemId = 1, kind = PotionKind.Health, amount = 50f },
            new PotionItem { itemId = 44, kind = PotionKind.Health, amount = 150f },
            new PotionItem { itemId = 2, kind = PotionKind.Mana, amount = 40f },
            new PotionItem { itemId = 45, kind = PotionKind.Mana, amount = 120f },
        };
        [Tooltip("Seconds before the same kind of potion can be used again.")]
        [SerializeField, Min(0f)] private float potionCooldownSeconds = 5f;

        [Header("Loot")]
        [SerializeField] private NetworkObject goldDropPrefab;
        [SerializeField] private NetworkObject fragmentDropPrefab;
        [SerializeField] private NetworkObject equipmentDropPrefab;
        [SerializeField] private NetworkObject chestPrefab;
        [SerializeField] private NetworkObject finalChestPrefab;
        [Tooltip("Guaranteed rare reward granted to every player on final-boss victory (separate from drop tables).")]
        [SerializeField] private RewardTable finalBossChestTable;
        [SerializeField, Min(0.05f)] private float pickupRadius = 0.3f;
        [SerializeField, Min(5f)] private float dropLifetimeSeconds = 90f;

        [Header("End of match")]
        [SerializeField, Min(2f)] private float resultScreenSeconds = 10f;

        [Header("Testing (temporary)")]
        [Tooltip("Every skill costs no mana. Turn off for real balancing.")]
        [SerializeField] private bool freeSkillMana = true;
        [Tooltip("No wave ever starts, so no enemies spawn. Turn off for real matches.")]
        [SerializeField] private bool disableEnemies;
        [Tooltip("Every hero skill is owned from the start of the run. Turn off for real matches.")]
        [SerializeField] private bool unlockAllSkills;

        public bool FreeSkillMana => freeSkillMana;
        public bool DisableEnemies => disableEnemies;
        public bool UnlockAllSkills => unlockAllSkills;

        public IReadOnlyList<WaveDefinition> Waves => waves;
        public IReadOnlyList<EnemyDefinition> EnemyCatalog => enemyCatalog;
        public float FirstWaveDelaySeconds => firstWaveDelaySeconds;
        public float IntermissionSeconds => intermissionSeconds;
        public int MaxAliveEnemies => maxAliveEnemies;
        public float SpawnRadiusMin => Mathf.Min(spawnRadiusMin, spawnRadiusMax);
        public float SpawnRadiusMax => Mathf.Max(spawnRadiusMin, spawnRadiusMax);
        public TeamExperienceCurve ExperienceCurve => experienceCurve;
        public SkillUnlockSchedule SkillSchedule => skillSchedule;
        public bool ReviveDeadPlayersBetweenWaves => reviveDeadPlayersBetweenWaves;
        public float ReviveHealthFraction => reviveHealthFraction;
        public float RespawnSeconds => respawnSeconds;
        public float GateDistance => gateDistance;
        public PassiveCatalog PassiveCatalog => passiveCatalog;
        public RunRewardItemMap RewardItemMap => rewardItemMap;
        public float GateSpread => gateSpread;
        public float RespawnProtectionSeconds => respawnProtectionSeconds;
        public System.Collections.Generic.IReadOnlyList<PotionItem> PotionItems => potionItems ?? System.Array.Empty<PotionItem>();
        public float PotionCooldownSeconds => potionCooldownSeconds;
        public NetworkObject GoldDropPrefab => goldDropPrefab;
        public NetworkObject FragmentDropPrefab => fragmentDropPrefab;
        public NetworkObject EquipmentDropPrefab => equipmentDropPrefab;
        public NetworkObject ChestPrefab => chestPrefab;
        public NetworkObject FinalChestPrefab => finalChestPrefab;
        public RewardTable FinalBossChestTable => finalBossChestTable;
        public float PickupRadius => pickupRadius;
        public float DropLifetimeSeconds => dropLifetimeSeconds;
        public float ResultScreenSeconds => resultScreenSeconds;
        public int WaveCount => waves.Count;

        public WaveDefinition GetWave(int waveNumber)
        {
            int index = waveNumber - 1;
            return index >= 0 && index < waves.Count ? waves[index] : null;
        }

        public int GetEnemyIndex(EnemyDefinition definition)
        {
            return definition == null ? -1 : enemyCatalog.IndexOf(definition);
        }

        public EnemyDefinition GetEnemy(int index)
        {
            return index >= 0 && index < enemyCatalog.Count ? enemyCatalog[index] : null;
        }

        public NetworkObject GetDropPrefab(RewardKind kind)
        {
            switch (kind)
            {
                case RewardKind.Gold:
                    return goldDropPrefab;
                case RewardKind.Fragment:
                case RewardKind.RareFragment:
                    return fragmentDropPrefab;
                default:
                    return equipmentDropPrefab;
            }
        }

        /// <summary>Checks the config against the fixed 20-wave design (boss waves, elites, catalog).</summary>
        public bool Validate(List<string> problems)
        {
            problems ??= new List<string>();
            if (waves.Count != WavePlanRules.WaveCount)
                problems.Add($"Expected {WavePlanRules.WaveCount} waves, found {waves.Count}.");

            for (int index = 0; index < waves.Count; index++)
            {
                int waveNumber = index + 1;
                WaveDefinition wave = waves[index];
                if (wave == null)
                {
                    problems.Add($"Wave {waveNumber} is missing.");
                    continue;
                }

                WaveKind expected = WavePlanRules.GetExpectedKind(waveNumber);
                if (wave.kind != expected)
                    problems.Add($"Wave {waveNumber} should be {expected} but is {wave.kind}.");

                bool hasEnemies = false;
                bool hasElite = false;
                bool hasBossTier = false;
                foreach (WaveSpawnEntry entry in wave.spawns)
                {
                    if (entry?.enemy == null || entry.count <= 0)
                        continue;

                    hasEnemies = true;
                    hasElite |= entry.enemy.Tier == EnemyTier.Elite;
                    hasBossTier |= expected == WaveKind.Boss
                        ? entry.enemy.Tier == EnemyTier.Boss
                        : entry.enemy.Tier == EnemyTier.MiniBoss;
                    if (!enemyCatalog.Contains(entry.enemy))
                        problems.Add($"Wave {waveNumber}: {entry.enemy.name} is not in the enemy catalog.");
                    if (entry.enemy.Prefab == null)
                        problems.Add($"Wave {waveNumber}: {entry.enemy.name} has no network prefab.");
                }

                if (!hasEnemies)
                    problems.Add($"Wave {waveNumber} spawns no enemies.");
                if (expected != WaveKind.Normal && !hasBossTier)
                    problems.Add($"Wave {waveNumber} must contain a {expected} enemy.");
                if (WavePlanRules.RequiresElites(waveNumber) && !hasElite)
                    problems.Add($"Wave {waveNumber} must contain Elite enemies.");
            }

            return problems.Count == 0;
        }
    }

    /// <summary>A bag item usable as a potion in a match: its item id, health or mana, and what one restores.</summary>
    [System.Serializable]
    public struct PotionItem
    {
        public int itemId;
        public PotionKind kind;
        [Min(0f)] public float amount;
    }
}
