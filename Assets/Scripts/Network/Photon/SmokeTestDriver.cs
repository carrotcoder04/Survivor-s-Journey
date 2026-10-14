using System;
using System.IO;
using Fusion;
using Gameplay;
using Gameplay.Progression;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Network.Photon
{
    /// <summary>
    /// LOCAL TEST TOOL. Drives a client through Create/Join -> Ready/Start -> gameplay without a human,
    /// so one dedicated server and two client builds can be smoke-tested from the command line:
    ///   client -smokeTest host  -smokeRoomFile room.txt -playerSlot 1
    ///   client -smokeTest guest -smokeRoomFile room.txt -playerSlot 2
    /// It only uses the normal client paths (UI methods, lobby RPCs, Fusion input), never server APIs.
    /// The host answers level-up choices immediately; the guest never answers, exercising the timeout.
    /// Inactive unless "-smokeTest" is on the command line.
    /// </summary>
    public sealed class SmokeTestDriver : MonoBehaviour
    {
        private const float LogIntervalSeconds = 5f;

        private string _role;
        private string _roomFile;
        private float _quitAt;
        private float _nextLog;
        private float _nextAction;
        private bool _requested;
        private bool _readySent;
        private bool _startSent;
        private bool _wasInGameplay;
        private float _holdStartSeconds;
        private float _allReadySince = -1f;
        private int _lastWave = -1;
        private int _lastLevel = -1;
        private MatchPhase _lastPhase = (MatchPhase)255;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (DedicatedServerLaunchOptions.IsDedicatedServerProcess || string.IsNullOrEmpty(GetArgument("-smokeTest")))
                return;

            GameObject host = new GameObject(nameof(SmokeTestDriver));
            DontDestroyOnLoad(host);
            host.AddComponent<SmokeTestDriver>();
        }

        private void Awake()
        {
            _role = GetArgument("-smokeTest").ToLowerInvariant();
            _roomFile = GetArgument("-smokeRoomFile");
            float quitAfter = float.TryParse(GetArgument("-smokeQuitAfter"), out float parsed) ? parsed : 1800f;
            _quitAt = Time.realtimeSinceStartup + quitAfter;
            _holdStartSeconds = float.TryParse(GetArgument("-smokeHoldStart"), out float hold) ? hold : 0f;
            FusionInputCollector.InputOverride = BuildBotInput;
            Log($"started as {_role}, room file '{_roomFile}', quit after {quitAfter:0}s");
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup > _quitAt)
            {
                Log("timeout reached, quitting");
                Application.Quit(2);
                return;
            }

            string scene = SceneManager.GetActiveScene().name;
            if (scene == "Home")
                DriveHome();
            else if (scene == "Multiplayer")
                DriveGameplay();
        }

        private void DriveHome()
        {
            HomeController home = FindFirstObjectByType<HomeController>();
            if (home == null || Time.realtimeSinceStartup < _nextAction)
                return;

            if (_wasInGameplay)
            {
                Log($"RETURNED_HOME status='{home.CurrentStatus}'");
                Application.Quit(0);
                return;
            }

            FusionLauncher launcher = FusionLauncher.Active;
            LobbyManager lobby = launcher != null ? launcher.LobbyManager : null;
            if (lobby != null && launcher.IsRunning)
            {
                DriveLobby(launcher, lobby);
                return;
            }

            if (_requested)
            {
                if (_role == "host" && !string.IsNullOrEmpty(_roomFile) && home.CurrentRoomCode.Length == 6 && !File.Exists(_roomFile))
                {
                    File.WriteAllText(_roomFile, home.CurrentRoomCode);
                    Log($"room code {home.CurrentRoomCode} written");
                }

                return;
            }

            if (_role == "host")
            {
                if (!string.IsNullOrEmpty(_roomFile) && File.Exists(_roomFile))
                    File.Delete(_roomFile);
                Log("requesting room creation");
                home.RequestCreateRoom();
                _requested = true;
            }
            else if (!string.IsNullOrEmpty(_roomFile) && File.Exists(_roomFile))
            {
                string code = File.ReadAllText(_roomFile).Trim();
                if (code.Length != 6)
                    return;

                Log($"joining room {code}");
                home.RequestJoinRoom(code);
                _requested = true;
            }

            _nextAction = Time.realtimeSinceStartup + 1f;
        }

        private void DriveLobby(FusionLauncher launcher, LobbyManager lobby)
        {
            _nextAction = Time.realtimeSinceStartup + 0.5f;
            HomeController home = FindFirstObjectByType<HomeController>();
            if (_role == "host" && !string.IsNullOrEmpty(_roomFile) && !File.Exists(_roomFile)
                && home != null && home.CurrentRoomCode.Length == 6)
            {
                File.WriteAllText(_roomFile, home.CurrentRoomCode);
                Log($"room code {home.CurrentRoomCode} written");
            }

            if (!_readySent && !lobby.IsLocalRoomLeader() && lobby.FindSlot(launcher.ActiveRunner.LocalPlayer) >= 0)
            {
                lobby.RequestReadyState(true);
                _readySent = true;
                Log("ready sent");
            }

            if (lobby.IsLocalRoomLeader() && !_startSent)
            {
                LobbyStartBlocker blocker = lobby.GetStartBlocker(launcher.ActiveRunner.LocalPlayer);
                if (blocker == LobbyStartBlocker.None && _allReadySince < 0f)
                    _allReadySince = Time.realtimeSinceStartup;
                if (blocker != LobbyStartBlocker.None)
                    _allReadySince = -1f;

                if (blocker == LobbyStartBlocker.None && Time.realtimeSinceStartup - _allReadySince >= _holdStartSeconds)
                {
                    _startSent = launcher.RequestMatchStart();
                    Log($"start requested: {_startSent}");
                }
                else if (Time.realtimeSinceStartup > _nextLog)
                {
                    _nextLog = Time.realtimeSinceStartup + LogIntervalSeconds;
                    Log($"lobby players={lobby.CountPlayers()} ready={lobby.CountReadyPlayers()} blocker={blocker}");
                }
            }
        }

        private void DriveGameplay()
        {
            _wasInGameplay = true;
            MatchDirector director = MatchDirector.Active;
            PlayerProgression local = PlayerProgression.FindLocal();
            if (director == null || director.Object == null || !director.Object.IsValid)
                return;

            if (_role == "host" && local != null && local.IsAwaitingChoice && Time.realtimeSinceStartup > _nextAction)
            {
                LevelUpOption option = local.GetOffer(0);
                local.RequestChoice(0);
                _nextAction = Time.realtimeSinceStartup + 0.5f;
                Log($"chose level-up option {option} at team level {director.LevelUpRoundLevel}");
            }

            bool changed = director.Phase != _lastPhase || director.WaveNumber != _lastWave || director.TeamLevel != _lastLevel;
            if (!changed && Time.realtimeSinceStartup < _nextLog)
                return;

            _lastPhase = director.Phase;
            _lastWave = director.WaveNumber;
            _lastLevel = director.TeamLevel;
            _nextLog = Time.realtimeSinceStartup + LogIntervalSeconds;
            CharacterVitals vitals = local != null && local.Controller != null ? local.Controller.Vitals : null;
            string skills = local != null
                ? $"{local.GetSkillLevel(0)}/{local.GetSkillLevel(1)}/{local.GetSkillLevel(2)}/{local.GetSkillLevel(3)}"
                : "-";
            Log($"phase={director.Phase} wave={director.WaveNumber} enemies={director.EnemiesAlive}+{director.EnemiesLeftToSpawn} " +
                $"teamLv={director.TeamLevel} exp={director.TeamExperience}/{director.ExperienceToNext} " +
                $"hp={(vitals != null ? vitals.CurrentHealth : 0f):0}/{(vitals != null ? vitals.MaxHealth : 0f):0} " +
                $"mp={(vitals != null ? vitals.CurrentMana : 0f):0} skills={skills} gold={(local != null ? local.Gold : 0)} " +
                $"chests={(local != null ? local.ChestsOpened : 0)} players={PlayerProgression.All.Count}");
        }

        /// <summary>Walks toward the closest enemy, keeps a little distance, and holds every attack button.</summary>
        private static NetworkPlayerInput BuildBotInput()
        {
            NetworkPlayerInput input = default;
            PlayerProgression local = PlayerProgression.FindLocal();
            if (local == null || local.Controller == null)
                return input;

            Vector2 position = local.Controller.transform.position;
            EnemyController closest = null;
            float closestDistance = float.PositiveInfinity;
            foreach (EnemyController enemy in EnemyController.All)
            {
                if (enemy == null || !enemy.IsAlive)
                    continue;

                float distance = ((Vector2)enemy.transform.position - position).sqrMagnitude;
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closest = enemy;
                }
            }

            if (closest != null)
            {
                Vector2 offset = (Vector2)closest.transform.position - position;
                float distance = offset.magnitude;
                Vector2 tangent = new Vector2(-offset.y, offset.x).normalized;
                input.Move = distance > 0.35f ? offset.normalized : tangent;
            }

            for (int button = 0; button < PlayerCombat.SlotCount; button++)
                input.Buttons.Set(button, true);

            return input;
        }

        private static string GetArgument(string name)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int index = 0; index < arguments.Length - 1; index++)
            {
                if (string.Equals(arguments[index], name, StringComparison.OrdinalIgnoreCase))
                    return arguments[index + 1];
            }

            return string.Empty;
        }

        private void Log(string message)
        {
            Debug.Log($"[SMOKE:{_role}] t={Time.realtimeSinceStartup:0.0} {message}");
        }
    }
}
