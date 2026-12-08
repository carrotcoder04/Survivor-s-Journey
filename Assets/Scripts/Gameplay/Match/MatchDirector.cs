using System;
using System.Collections.Generic;
using Fusion;
using Gameplay.Combat;
using Gameplay.Data;
using Gameplay.Environment;
using Gameplay.Progression;
using UnityEngine;

namespace Network.Photon
{
    public enum MatchPhase : byte
    {
        WaitingForPlayers = 0,
        Countdown = 1,
        WaveActive = 2,
        Intermission = 3,
        Victory = 5,
        Defeat = 6
    }

    /// <summary>
    /// Server-authoritative run director placed in the Multiplayer scene (scene NetworkObject).
    /// It alone decides waves, spawns, boss timing, shared team EXP/level (one skill point per level
    /// for every player) and the final result. All of it is replicated through networked properties so late or reconnecting
    /// clients render the current state; nothing here is driven by RPCs or client callbacks, which
    /// is what makes spawns and grants happen exactly once.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class MatchDirector : NetworkBehaviour
    {
        private const float WaitForPlayersTimeoutSeconds = 20f;
        private const long WaveCompletionGrantBase = 1_000_000L;
        private const long FinalChestGrantId = 2_000_000L;

        [SerializeField] private MatchConfig config;

        [Networked] public MatchPhase Phase { get; private set; }
        [Networked] public int WaveNumber { get; private set; }
        [Networked] public int WavesCleared { get; private set; }
        [Networked] public int EnemiesAlive { get; private set; }
        [Networked] public int EnemiesLeftToSpawn { get; private set; }
        [Networked] public int TeamLevel { get; private set; }
        [Networked] public int TeamExperience { get; private set; }
        [Networked] public int ExperienceToNext { get; private set; }
        /// <summary>Defend-core mode: open enemy gates as a SpawnGate bitmask, picked once at wave 1.</summary>
        [Networked] public int ActiveGates { get; private set; }
        [Networked] private TickTimer _phaseTimer { get; set; }
        [Networked] private TickTimer _spawnTimer { get; set; }
        [Networked] private TickTimer _resultTimer { get; set; }
        [Networked] private NetworkBool _resultReported { get; set; }

        private const int RingSpawn = -1;

        // Catalog index + gate (SpawnGate, or RingSpawn around the players when there is no core).
        private readonly Queue<(int catalogIndex, int gate)> _spawnQueue = new Queue<(int, int)>();
        private readonly List<SpawnGate> _gates = new List<SpawnGate>();
        private readonly OneTimeGrantRegistry _grants = new OneTimeGrantRegistry();
        private System.Random _random;
        private int _nextSpawnSerial;

        public static MatchDirector Active { get; private set; }

        /// <summary>
        /// Last result seen by this peer. Survives the director's despawn so the client can show the
        /// outcome on Home after the server shuts the session down.
        /// </summary>
        public static MatchPhase? LastObservedResult { get; private set; }

        public static void ClearObservedResult()
        {
            LastObservedResult = null;
        }
        public static MatchConfig Config => Active != null ? Active.config : null;

        /// <summary>
        /// Players and enemies act only while this is true. The result screen freezes the simulation
        /// for everyone; scenes without a director (tests) are always running.
        /// </summary>
        public static bool IsGameplayRunning
        {
            get
            {
                if (Active == null || Active.Object == null || !Active.Object.IsValid)
                    return true;

                MatchPhase phase = Active.Phase;
                return phase != MatchPhase.Victory && phase != MatchPhase.Defeat;
            }
        }

        public bool IsFinished => Phase == MatchPhase.Victory || Phase == MatchPhase.Defeat;
        public float PhaseSecondsRemaining => GetRemaining(_phaseTimer);
        public float ResultSecondsRemaining => GetRemaining(_resultTimer);
        public int WaveCount => config != null ? config.WaveCount : WavePlanRules.WaveCount;

        public override void Spawned()
        {
            Active = this;
            LastObservedResult = null;
            PlayerProgression.PlayerSpawned += HandlePlayerSpawned;
            foreach (PlayerProgression player in PlayerProgression.All)
                HandlePlayerSpawned(player);

            if (!HasStateAuthority)
                return;

            if (config == null)
            {
                Debug.LogError("[MATCH] MatchDirector has no MatchConfig; the run cannot start.", this);
                return;
            }

            List<string> problems = new List<string>();
            if (!config.Validate(problems))
                Debug.LogWarning("[MATCH] MatchConfig does not match the 20-wave design:\n" + string.Join("\n", problems), this);

            _random = new System.Random(Guid.NewGuid().GetHashCode());
            TeamLevel = 1;
            TeamExperience = 0;
            ExperienceToNext = config.ExperienceCurve.ExpToNext(1);
            Phase = MatchPhase.WaitingForPlayers;
            _phaseTimer = TickTimer.CreateFromSeconds(Runner, WaitForPlayersTimeoutSeconds);
        }

        public override void Render()
        {
            if (IsFinished)
                LastObservedResult = Phase;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            PlayerProgression.PlayerSpawned -= HandlePlayerSpawned;
            if (Active == this)
                Active = null;
        }

        private void HandlePlayerSpawned(PlayerProgression player)
        {
            if (player == null || config == null)
                return;

            player.BindSchedule(config.SkillSchedule);
            if (!HasStateAuthority)
                return;

            // A player joining mid-run gets the points of every team level already reached.
            player.ServerGrantSkillPoints(TeamLevel - 1);
            if (config.UnlockAllSkills)
                player.UnlockAllSkills();
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || config == null)
                return;

            EnemiesAlive = CountLivingEnemies();
            LogServerSummary();

            // Checked before the wave tick so a core that falls with the last enemy is still a defeat.
            DefenseCore core = DefenseCore.Current;
            bool running = !IsFinished && Phase != MatchPhase.WaitingForPlayers;
            if (running && core != null && !core.IsAlive)
            {
                FinishMatch(MatchPhase.Defeat);
                return;
            }

            switch (Phase)
            {
                case MatchPhase.WaitingForPlayers:
                    TickWaitingForPlayers();
                    break;
                case MatchPhase.Countdown:
                case MatchPhase.Intermission:
                    if (!config.DisableEnemies && _phaseTimer.ExpiredOrNotRunning(Runner))
                        StartWave(WaveNumber + 1);
                    break;
                case MatchPhase.WaveActive:
                    TickWave();
                    break;
                case MatchPhase.Victory:
                case MatchPhase.Defeat:
                    TickResult();
                    return;
            }

            if (IsFinished || Phase == MatchPhase.WaitingForPlayers)
                return;

            if (core != null)
            {
                TickRespawns(core);
                return;
            }

            if (AreAllPlayersDead())
            {
                FinishMatch(MatchPhase.Defeat);
                return;
            }
        }

        /// <summary>Defend-core mode: a dead player comes back next to the core after RespawnSeconds.</summary>
        private void TickRespawns(DefenseCore core)
        {
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player == null || player.Controller == null)
                    continue;

                if (!player.Controller.IsDead)
                {
                    player.RespawnTimer = TickTimer.None;
                    continue;
                }

                if (!player.RespawnTimer.IsRunning)
                {
                    player.RespawnTimer = TickTimer.CreateFromSeconds(Runner, config.RespawnSeconds);
                    continue;
                }

                if (!player.RespawnTimer.Expired(Runner))
                    continue;

                double angle = _random.NextDouble() * Math.PI * 2d;
                Vector2 offset = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * (core.Radius + 0.3f);
                player.Controller.ServerTeleport(core.Position + offset);
                player.Controller.Vitals.TryRevive(config.ReviveHealthFraction);
                player.RespawnTimer = TickTimer.None;
                player.SpawnProtection = TickTimer.CreateFromSeconds(Runner, config.RespawnProtectionSeconds);
            }
        }

        // ---------------------------------------------------------------- waves

        private void TickWaitingForPlayers()
        {
            int expected = FusionLauncher.Active != null && FusionLauncher.Active.LobbyManager != null
                ? FusionLauncher.Active.LobbyManager.CountPlayers()
                : 0;
            int spawned = PlayerProgression.All.Count;
            bool everyoneSpawned = spawned > 0 && spawned >= expected;
            if (!everyoneSpawned && !(spawned > 0 && _phaseTimer.Expired(Runner)))
                return;

            Phase = MatchPhase.Countdown;
            _phaseTimer = TickTimer.CreateFromSeconds(Runner, config.FirstWaveDelaySeconds);
            // Gates open now, so players see where the first wave will come from during the countdown.
            EnsureGates();
            Debug.Log($"[MATCH] {spawned} player(s) ready. First wave in {config.FirstWaveDelaySeconds:0.#}s.");
        }

        private void StartWave(int waveNumber)
        {
            WaveDefinition wave = config.GetWave(waveNumber);
            if (wave == null)
            {
                FinishMatch(MatchPhase.Victory);
                return;
            }

            WaveNumber = waveNumber;
            Phase = MatchPhase.WaveActive;
            EnsureGates();

            BuildSpawnQueue(wave);
            EnemiesLeftToSpawn = _spawnQueue.Count;
            _spawnTimer = TickTimer.CreateFromSeconds(Runner, 0.5f);

            if (DefenseCore.Current == null && config.ReviveDeadPlayersBetweenWaves && waveNumber > 1)
                ReviveDeadPlayers();

            Debug.Log($"[MATCH] Wave {waveNumber}/{WaveCount} ({wave.kind}) started: {_spawnQueue.Count} enemies.");
        }

        /// <summary>Defend-core mode: opens one gate per player, once per run.</summary>
        private void EnsureGates()
        {
            if (DefenseCore.Current == null || ActiveGates != 0)
                return;

            ActiveGates = SpawnGateRules.PickGates(PlayerProgression.All.Count, _random);
            SpawnGateRules.GetGates(ActiveGates, _gates);
            Debug.Log($"[MATCH] Gates open: {string.Join(", ", _gates)}.");
        }

        /// <summary>
        /// Regular enemies are shuffled; the mini boss / boss is queued last, so it appears after its adds.
        /// Every open gate spawns the whole wave (two gates = twice the enemies), alternating gates.
        /// </summary>
        private void BuildSpawnQueue(WaveDefinition wave)
        {
            _spawnQueue.Clear();
            bool useGates = DefenseCore.Current != null && _gates.Count > 0;
            List<int> regular = new List<int>();
            List<int> bosses = new List<int>();
            foreach (WaveSpawnEntry entry in wave.spawns)
            {
                int index = config.GetEnemyIndex(entry?.enemy);
                if (index < 0 || entry.enemy.Prefab == null)
                    continue;

                List<int> target = entry.enemy.IsBossLike ? bosses : regular;
                for (int count = 0; count < entry.count; count++)
                    target.Add(index);
            }

            for (int index = regular.Count - 1; index > 0; index--)
            {
                int swap = _random.Next(index + 1);
                (regular[index], regular[swap]) = (regular[swap], regular[index]);
            }

            EnqueueForGates(regular, useGates);
            EnqueueForGates(bosses, useGates);
        }

        private void EnqueueForGates(List<int> catalogIndices, bool useGates)
        {
            foreach (int index in catalogIndices)
            {
                if (!useGates)
                {
                    _spawnQueue.Enqueue((index, RingSpawn));
                    continue;
                }

                foreach (SpawnGate gate in _gates)
                    _spawnQueue.Enqueue((index, (int)gate));
            }
        }

        private void TickWave()
        {
            WaveDefinition wave = config.GetWave(WaveNumber);
            if (_spawnQueue.Count > 0
                && _spawnTimer.ExpiredOrNotRunning(Runner)
                && EnemiesAlive < config.MaxAliveEnemies)
            {
                (int catalogIndex, int gate) = _spawnQueue.Dequeue();
                SpawnEnemy(catalogIndex, gate, wave);
                EnemiesLeftToSpawn = _spawnQueue.Count;
                _spawnTimer = TickTimer.CreateFromSeconds(Runner, wave != null ? wave.spawnInterval : 0.6f);
            }

            if (_spawnQueue.Count == 0 && CountLivingEnemies() == 0)
                CompleteWave();
        }

        private void SpawnEnemy(int catalogIndex, int gate, WaveDefinition wave)
        {
            EnemyDefinition definition = config.GetEnemy(catalogIndex);
            if (definition == null || definition.Prefab == null)
                return;

            int serial = ++_nextSpawnSerial;
            DefenseCore core = DefenseCore.Current;
            Vector2 position = gate == RingSpawn || core == null
                ? PickSpawnPosition()
                : PickGatePosition((SpawnGate)gate, core.Position);
            float healthMultiplier = wave != null ? wave.healthMultiplier : 1f;
            float damageMultiplier = wave != null ? wave.damageMultiplier : 1f;
            int waveNumber = WaveNumber;
            NetworkObject spawned = Runner.Spawn(
                definition.Prefab,
                position,
                Quaternion.identity,
                null,
                (runner, created) =>
                {
                    EnemyController enemy = created.GetComponent<EnemyController>();
                    if (enemy != null)
                        enemy.ServerInitialize(catalogIndex, waveNumber, serial, healthMultiplier, damageMultiplier);
                });

            if (spawned == null)
            {
                Debug.LogError($"[MATCH] Failed to spawn {definition.name}.", this);
                return;
            }

            if (definition.IsBossLike)
                Debug.Log($"[MATCH] {definition.Tier} '{definition.DisplayName}' appeared in wave {WaveNumber}.");
        }

        private Vector2 PickSpawnPosition()
        {
            Vector2 center = Vector2.zero;
            int living = 0;
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player == null || player.Controller == null || player.Controller.IsDead)
                    continue;

                center += (Vector2)player.Controller.transform.position;
                living++;
            }

            if (living > 0)
                center /= living;

            double angle = _random.NextDouble() * Math.PI * 2d;
            float radius = Mathf.Lerp(config.SpawnRadiusMin, config.SpawnRadiusMax, (float)_random.NextDouble());
            return BattleMapBounds.Clamp(center + new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * radius);
        }

        private Vector2 PickGatePosition(SpawnGate gate, Vector2 coreCenter)
        {
            double angle = _random.NextDouble() * Math.PI * 2d;
            float spread = config.GateSpread * (float)Math.Sqrt(_random.NextDouble());
            Vector2 jitter = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * spread;
            return BattleMapBounds.Clamp(GatePosition(gate, coreCenter) + jitter);
        }

        /// <summary>Cổng quái ở rìa map theo hướng của nó (Gate Distance lớn hơn map thì bị kéo về mép, lùi vào GateEdgeInset).</summary>
        public static Vector2 GatePosition(SpawnGate gate, Vector2 coreCenter)
        {
            float distance = Config != null ? Config.GateDistance : 3f;
            return BattleMapBounds.Clamp(SpawnGateRules.GetGatePosition(gate, coreCenter, distance), GateEdgeInset);
        }

        private const float GateEdgeInset = 0.6f;

        private void CompleteWave()
        {
            if (!_grants.TryGrant(WaveCompletionGrantBase + WaveNumber))
                return;

            WaveDefinition wave = config.GetWave(WaveNumber);
            WavesCleared = WaveNumber;
            AddExperience(wave != null ? wave.completionExperience : 0);
            Debug.Log($"[MATCH] Wave {WaveNumber} cleared.");

            if (WavePlanRules.IsFinalWave(WaveNumber) || WaveNumber >= config.WaveCount)
            {
                FinishMatch(MatchPhase.Victory);
                return;
            }

            Phase = MatchPhase.Intermission;
            _phaseTimer = TickTimer.CreateFromSeconds(Runner, config.IntermissionSeconds);
        }

        // ---------------------------------------------------------------- kills, EXP, loot

        /// <summary>
        /// Server: called once per enemy death (EnemyController guards with a networked flag, and the
        /// spawn serial is registered here as a second guard), so EXP and drops are granted once.
        /// </summary>
        public void ServerOnEnemyKilled(EnemyController enemy)
        {
            if (!HasStateAuthority || enemy == null || IsFinished || !_grants.TryGrant(enemy.SpawnSerial))
                return;

            EnemyDefinition definition = enemy.Definition;
            if (definition == null)
                return;

            AddExperience(definition.Experience);
            Vector2 position = enemy.transform.position;
            if (definition.DropTable != null && _random.NextDouble() < definition.DropChance)
            {
                // The drop lands a little away from the body, so it reads as flung out (LootDrop hops it there).
                double angle = _random.NextDouble() * Math.PI * 2d;
                float distance = 0.08f + (float)_random.NextDouble() * 0.1f;
                Vector2 scatter = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * distance;
                SpawnRewardDrop(position + scatter, definition.DropTable.Roll(_random));
            }

            if (definition.ChestTable != null)
                SpawnChest(config.ChestPrefab, position + new Vector2(0.15f, 0f), definition.ChestTable, false);
        }

        private void AddExperience(int amount)
        {
            if (amount <= 0)
                return;

            TeamExperienceResult result = TeamExperienceRules.Add(config.ExperienceCurve, TeamLevel, TeamExperience, amount);
            TeamExperience = result.Experience;
            if (result.LevelsGained > 0)
            {
                TeamLevel = result.Level;
                GrantSkillPointsToAll(result.LevelsGained);
                Debug.Log($"[MATCH] Team reached level {TeamLevel}.");
            }

            ExperienceToNext = config.ExperienceCurve.ExpToNext(TeamLevel);
        }

        private void SpawnRewardDrop(Vector2 position, RewardRoll roll)
        {
            NetworkObject prefab = config.GetDropPrefab(roll.Kind);
            if (prefab == null || roll.IsEmpty)
                return;

            Runner.Spawn(prefab, position, Quaternion.identity, null, (runner, created) =>
                created.GetComponent<LootDrop>()?.ServerInitializeReward(position, roll, config.DropLifetimeSeconds));
        }

        private void SpawnChest(NetworkObject prefab, Vector2 position, RewardTable table, bool alreadyOpened)
        {
            if (prefab == null)
                return;

            System.Random random = _random;
            Runner.Spawn(prefab, position, Quaternion.identity, null, (runner, created) =>
                created.GetComponent<LootDrop>()?.ServerInitializeChest(position, table, random, config.DropLifetimeSeconds, alreadyOpened));
        }

        // ---------------------------------------------------------------- level-up

        /// <summary>
        /// Testing: one team level without EXP (Space in the editor / dev builds). Ignored by release
        /// servers, after the match ended and at the max level.
        /// </summary>
        public void ServerDebugAddLevel()
        {
            if (!HasStateAuthority || config == null || IsFinished || !(Application.isEditor || Debug.isDebugBuild))
                return;

            if (TeamLevel >= config.ExperienceCurve.MaxLevel)
            {
                Debug.Log($"[MATCH] Debug level-up ignored: team is at max level {TeamLevel}.");
                return;
            }

            TeamLevel++;
            TeamExperience = 0;
            ExperienceToNext = config.ExperienceCurve.ExpToNext(TeamLevel);
            GrantSkillPointsToAll(1);
            Debug.Log($"[MATCH] Debug level-up to {TeamLevel}.");
        }

        private void GrantSkillPointsToAll(int amount)
        {
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                player?.ServerGrantSkillPoints(amount);
                // Each level also lets every player pick one passive out of three.
                player?.ServerGrantPassivePicks(amount);
            }
        }

        // ---------------------------------------------------------------- end of match

        private bool AreAllPlayersDead()
        {
            IReadOnlyList<PlayerProgression> players = PlayerProgression.All;
            if (players.Count == 0)
                return false;

            // A disconnected player's character stands still and is left alone by enemies, so it does not keep
            // the run alive; with nobody connected the run waits for a rejoin instead of ending.
            bool anyConnected = false;
            foreach (PlayerProgression player in players)
            {
                if (player == null || player.Controller == null || player.IsDisconnected)
                    continue;

                anyConnected = true;
                if (!player.Controller.IsDead)
                    return false;
            }

            return anyConnected;
        }

        /// <summary>
        /// Locks the result exactly once: stops spawning, freezes gameplay, grants the final chest on
        /// victory and starts the result screen timer. The backend is notified when the timer ends.
        /// </summary>
        private void FinishMatch(MatchPhase result)
        {
            if (IsFinished)
                return;

            _spawnQueue.Clear();
            EnemiesLeftToSpawn = 0;
            Phase = result;
            _resultTimer = TickTimer.CreateFromSeconds(Runner, config.ResultScreenSeconds);

            if (result == MatchPhase.Victory && _grants.TryGrant(FinalChestGrantId))
                GrantFinalBossChest();

            Debug.Log($"[MATCH] Match finished: {result} after {WavesCleared} wave(s), team level {TeamLevel}.");
        }

        /// <summary>
        /// The final boss chest is a separate guaranteed rare reward for every player, independent of the
        /// boss drop table. It is opened automatically; a chest visual is spawned for feedback.
        /// </summary>
        private void GrantFinalBossChest()
        {
            RewardTable table = config.FinalBossChestTable;
            if (table == null)
                return;

            Vector2 center = Vector2.zero;
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player == null)
                    continue;

                player.ServerGrantReward(table.Roll(_random));
                player.ServerCountChest();
                if (player.Controller != null)
                    center = player.Controller.transform.position;
            }

            SpawnChest(config.FinalChestPrefab, center + new Vector2(0f, 0.35f), table, true);
        }

        private void TickResult()
        {
            if (_resultReported || !_resultTimer.Expired(Runner))
                return;

            _resultReported = true;
            MatchEndReport report = BuildReport();
            FusionLauncher.Active?.ReportAuthoritativeMatchEnded(report.outcome, report);
        }

        private MatchEndReport BuildReport()
        {
            List<MatchEndPlayerReward> rewards = new List<MatchEndPlayerReward>();
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player == null)
                    continue;

                // The character id is kept on the character, so a player who is disconnected at the end still gets
                // their rewards (the backend only pays characters that played in this match).
                string userId = player.ServerCharacterId > 0 ? player.ServerCharacterId.ToString() : null;
                if (userId == null && (FusionLauncher.Active == null
                    || !FusionLauncher.Active.TryGetAdmittedUserId(player.Object.InputAuthority, out userId)))
                {
                    continue;
                }

                rewards.Add(player.BuildRewardReport(userId));
            }

            return new MatchEndReport
            {
                outcome = Phase == MatchPhase.Victory ? "Victory" : "Defeat",
                wavesCleared = WavesCleared,
                teamLevel = TeamLevel,
                rewards = rewards.ToArray()
            };
        }

        // ---------------------------------------------------------------- helpers

        private float _nextSummaryLog;

        /// <summary>Low-frequency server log line for diagnosing live matches (positions, HP, enemy states).</summary>
        private void LogServerSummary()
        {
            if (Time.realtimeSinceStartup < _nextSummaryLog || Phase == MatchPhase.WaitingForPlayers)
                return;

            _nextSummaryLog = Time.realtimeSinceStartup + 10f;
            System.Text.StringBuilder line = new System.Text.StringBuilder(256);
            line.Append($"[MATCH] {Phase} wave={WaveNumber} lv={TeamLevel} exp={TeamExperience}/{ExperienceToNext} enemies={EnemiesAlive}+{EnemiesLeftToSpawn} |");
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player == null || player.Controller == null || player.Controller.Vitals == null)
                    continue;

                Vector2 position = player.Controller.transform.position;
                line.Append($" P{player.Object.InputAuthority.PlayerId}({position.x:0.00},{position.y:0.00}) hp={player.Controller.Vitals.CurrentHealth:0} mp={player.Controller.Vitals.CurrentMana:0};");
            }

            int shown = 0;
            foreach (EnemyController enemy in EnemyController.All)
            {
                if (enemy == null || !enemy.IsAlive || shown++ >= 3)
                    continue;

                Vector2 position = enemy.transform.position;
                line.Append($" E{enemy.SpawnSerial}[{enemy.State}]({position.x:0.00},{position.y:0.00}) hp={enemy.Vitals.CurrentHealth:0};");
            }

            Debug.Log(line.ToString());
        }

        private void ReviveDeadPlayers()
        {
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player != null && player.Controller != null && player.Controller.IsDead)
                    player.Controller.Vitals.TryRevive(config.ReviveHealthFraction);
            }
        }

        private static int CountLivingEnemies()
        {
            int count = 0;
            foreach (EnemyController enemy in EnemyController.All)
            {
                if (enemy != null && enemy.IsAlive)
                    count++;
            }

            return count;
        }

        private float GetRemaining(TickTimer timer)
        {
            if (Runner == null || timer.ExpiredOrNotRunning(Runner))
                return 0f;

            return timer.RemainingTime(Runner) ?? 0f;
        }
    }
}
