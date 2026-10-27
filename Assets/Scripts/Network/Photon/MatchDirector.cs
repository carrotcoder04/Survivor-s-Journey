using System;
using System.Collections.Generic;
using Fusion;
using Gameplay.Data;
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
        LevelUpChoice = 4,
        Victory = 5,
        Defeat = 6
    }

    /// <summary>
    /// Server-authoritative run director placed in the Multiplayer scene (scene NetworkObject).
    /// It alone decides waves, spawns, boss timing, shared team EXP/level, level-up rounds and the
    /// final result. All of it is replicated through networked properties so late or reconnecting
    /// clients render the current state; nothing here is driven by RPCs or client callbacks, which
    /// is what makes spawns and grants happen exactly once.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MatchDirector : NetworkBehaviour
    {
        private const float WaitForPlayersTimeoutSeconds = 20f;
        private const long WaveCompletionGrantBase = 1_000_000L;
        private const long FinalChestGrantId = 2_000_000L;

        [SerializeField] private MatchConfig config;

        [Networked] public MatchPhase Phase { get; private set; }
        [Networked] private MatchPhase _resumePhase { get; set; }
        [Networked] public int WaveNumber { get; private set; }
        [Networked] public int WavesCleared { get; private set; }
        [Networked] public int EnemiesAlive { get; private set; }
        [Networked] public int EnemiesLeftToSpawn { get; private set; }
        [Networked] public int TeamLevel { get; private set; }
        [Networked] public int TeamExperience { get; private set; }
        [Networked] public int ExperienceToNext { get; private set; }
        [Networked] public int PendingLevelUps { get; private set; }
        [Networked] public int LevelUpRoundLevel { get; private set; }
        [Networked] public int ChoicesPending { get; private set; }
        [Networked] public int ChoicesTotal { get; private set; }
        [Networked] public NetworkId BossId { get; private set; }
        [Networked] private TickTimer _phaseTimer { get; set; }
        [Networked] private TickTimer _spawnTimer { get; set; }
        [Networked] private TickTimer _levelUpTimer { get; set; }
        [Networked] private float _pausedPhaseSeconds { get; set; }
        [Networked] private TickTimer _resultTimer { get; set; }
        [Networked] private NetworkBool _resultReported { get; set; }

        private readonly Queue<int> _spawnQueue = new Queue<int>();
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
        /// Players and enemies act only while this is true. Level-up choices and the result screen
        /// freeze the simulation for everyone; scenes without a director (tests) are always running.
        /// </summary>
        public static bool IsGameplayRunning
        {
            get
            {
                if (Active == null || Active.Object == null || !Active.Object.IsValid)
                    return true;

                MatchPhase phase = Active.Phase;
                return phase != MatchPhase.LevelUpChoice && phase != MatchPhase.Victory && phase != MatchPhase.Defeat;
            }
        }

        public bool IsFinished => Phase == MatchPhase.Victory || Phase == MatchPhase.Defeat;
        public float LevelUpSecondsRemaining => GetRemaining(_levelUpTimer);
        public float PhaseSecondsRemaining => Phase == MatchPhase.LevelUpChoice ? _pausedPhaseSeconds : GetRemaining(_phaseTimer);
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
            BossId = default;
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

            player.BindStatBoosts(config.StatBoosts);
            if (config.UnlockAllSkills)
                player.UnlockAllSkills();
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || config == null)
                return;

            EnemiesAlive = CountLivingEnemies();
            LogServerSummary();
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
                case MatchPhase.LevelUpChoice:
                    TickLevelUpChoice();
                    break;
                case MatchPhase.Victory:
                case MatchPhase.Defeat:
                    TickResult();
                    return;
            }

            if (IsFinished || Phase == MatchPhase.WaitingForPlayers)
                return;

            if (AreAllPlayersDead())
            {
                FinishMatch(MatchPhase.Defeat);
                return;
            }

            if (Phase != MatchPhase.LevelUpChoice && PendingLevelUps > 0)
                BeginLevelUpRound(true);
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
            BossId = default;
            BuildSpawnQueue(wave);
            EnemiesLeftToSpawn = _spawnQueue.Count;
            _spawnTimer = TickTimer.CreateFromSeconds(Runner, 0.5f);

            if (config.ReviveDeadPlayersBetweenWaves && waveNumber > 1)
                ReviveDeadPlayers();

            Debug.Log($"[MATCH] Wave {waveNumber}/{WaveCount} ({wave.kind}) started: {_spawnQueue.Count} enemies.");
        }

        /// <summary>
        /// Regular enemies are shuffled; the mini boss / boss is queued last, so it appears after its adds.
        /// </summary>
        private void BuildSpawnQueue(WaveDefinition wave)
        {
            _spawnQueue.Clear();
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

            foreach (int index in regular)
                _spawnQueue.Enqueue(index);
            foreach (int index in bosses)
                _spawnQueue.Enqueue(index);
        }

        private void TickWave()
        {
            WaveDefinition wave = config.GetWave(WaveNumber);
            if (_spawnQueue.Count > 0
                && _spawnTimer.ExpiredOrNotRunning(Runner)
                && EnemiesAlive < config.MaxAliveEnemies)
            {
                SpawnEnemy(_spawnQueue.Dequeue(), wave);
                EnemiesLeftToSpawn = _spawnQueue.Count;
                _spawnTimer = TickTimer.CreateFromSeconds(Runner, wave != null ? wave.spawnInterval : 0.6f);
            }

            if (_spawnQueue.Count == 0 && CountLivingEnemies() == 0)
                CompleteWave();
        }

        private void SpawnEnemy(int catalogIndex, WaveDefinition wave)
        {
            EnemyDefinition definition = config.GetEnemy(catalogIndex);
            if (definition == null || definition.Prefab == null)
                return;

            int serial = ++_nextSpawnSerial;
            Vector2 position = PickSpawnPosition();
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
            {
                BossId = spawned.Id;
                Debug.Log($"[MATCH] {definition.Tier} '{definition.DisplayName}' appeared in wave {WaveNumber}.");
            }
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
            return center + new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * radius;
        }

        private void CompleteWave()
        {
            if (!_grants.TryGrant(WaveCompletionGrantBase + WaveNumber))
                return;

            WaveDefinition wave = config.GetWave(WaveNumber);
            WavesCleared = WaveNumber;
            BossId = default;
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
                SpawnRewardDrop(position, definition.DropTable.Roll(_random));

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
                PendingLevelUps += result.LevelsGained;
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
        /// One round per level gained. The whole team pauses, every player gets their own offers, and the
        /// round ends when all chose or the configurable timeout auto-picks the first (mandatory) option.
        /// </summary>
        private void BeginLevelUpRound(bool firstRound)
        {
            if (firstRound)
            {
                _resumePhase = Phase;
                _pausedPhaseSeconds = GetRemaining(_phaseTimer);
            }

            Phase = MatchPhase.LevelUpChoice;
            LevelUpRoundLevel = TeamLevel - PendingLevelUps + 1;

            int awaiting = 0;
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player != null && player.ServerPresentOffers(config.SkillSchedule, LevelUpRoundLevel, _random))
                    awaiting++;
            }

            ChoicesTotal = awaiting;
            ChoicesPending = awaiting;
            _levelUpTimer = TickTimer.CreateFromSeconds(Runner, config.LevelUpChoiceTimeoutSeconds);
            Debug.Log($"[MATCH] Level-up round for level {LevelUpRoundLevel}: {awaiting} player(s) choosing.");
        }

        private void TickLevelUpChoice()
        {
            int pending = 0;
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player != null && player.IsAwaitingChoice)
                    pending++;
            }

            ChoicesPending = pending;
            bool timedOut = _levelUpTimer.Expired(Runner);
            if (pending > 0 && !timedOut)
                return;

            if (timedOut && pending > 0)
            {
                foreach (PlayerProgression player in PlayerProgression.All)
                    player?.ServerAutoChoose();
                Debug.Log($"[MATCH] Level-up choice timed out; {pending} player(s) got the default option.");
            }

            PendingLevelUps = Mathf.Max(0, PendingLevelUps - 1);
            ChoicesPending = 0;
            if (PendingLevelUps > 0)
            {
                BeginLevelUpRound(false);
                return;
            }

            Phase = _resumePhase;
            if (Phase == MatchPhase.Countdown || Phase == MatchPhase.Intermission)
                _phaseTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0.5f, _pausedPhaseSeconds));
        }

        // ---------------------------------------------------------------- end of match

        private bool AreAllPlayersDead()
        {
            IReadOnlyList<PlayerProgression> players = PlayerProgression.All;
            if (players.Count == 0)
                return false;

            foreach (PlayerProgression player in players)
            {
                if (player != null && player.Controller != null && !player.Controller.IsDead)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Locks the result exactly once: stops spawning, freezes gameplay, grants the final chest on
        /// victory and starts the result screen timer. The backend is notified when the timer ends.
        /// </summary>
        private void FinishMatch(MatchPhase result)
        {
            if (IsFinished)
                return;

            foreach (PlayerProgression player in PlayerProgression.All)
                player?.ServerCancelChoice();

            _spawnQueue.Clear();
            EnemiesLeftToSpawn = 0;
            PendingLevelUps = 0;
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
                if (player == null || FusionLauncher.Active == null
                    || !FusionLauncher.Active.TryGetAdmittedUserId(player.Object.InputAuthority, out string userId))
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
