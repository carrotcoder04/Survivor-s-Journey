using System;
using Fusion;
using UnityEngine.SceneManagement;

namespace Network.Photon
{
    /// <summary>
    /// Validates and requests the two network scene transitions used by a match.
    /// </summary>
    public sealed class FusionSceneTransition
    {
        private readonly string _loadingSceneName;
        private readonly string _gameplaySceneName;

        public FusionSceneTransition(string loadingSceneName, string gameplaySceneName)
        {
            _loadingSceneName = loadingSceneName;
            _gameplaySceneName = gameplaySceneName;
        }

        public bool IsLoadingSceneActive => IsActiveScene(_loadingSceneName);
        public bool IsGameplaySceneActive => IsActiveScene(_gameplaySceneName);

        public bool Validate(out string error)
        {
            if (GetBuildIndex(_loadingSceneName) < 0)
            {
                error = $"Loading scene is missing from Build Settings: {_loadingSceneName}.";
                return false;
            }

            if (GetBuildIndex(_gameplaySceneName) < 0)
            {
                error = $"Gameplay scene is missing from Build Settings: {_gameplaySceneName}.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        public bool TryLoadLoading(NetworkRunner runner, out string error)
        {
            return TryLoad(runner, _loadingSceneName, "loading", out error);
        }

        public bool TryLoadGameplay(NetworkRunner runner, out string error)
        {
            return TryLoad(runner, _gameplaySceneName, "gameplay", out error);
        }

        private bool TryLoad(NetworkRunner runner, string sceneName, string label, out string error)
        {
            if (runner == null || !runner.IsRunning || !runner.IsServer)
            {
                error = "Only a running dedicated server can request a network scene transition.";
                return false;
            }

            int buildIndex = GetBuildIndex(sceneName);
            if (buildIndex < 0)
            {
                error = $"{label} scene is missing from Build Settings: {sceneName}.";
                return false;
            }

            runner.LoadScene(SceneRef.FromIndex(buildIndex));
            error = string.Empty;
            return true;
        }

        private static bool IsActiveScene(string sceneName)
        {
            return string.Equals(
                SceneManager.GetActiveScene().name,
                sceneName,
                StringComparison.OrdinalIgnoreCase);
        }

        private static int GetBuildIndex(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
                return -1;

            string path = sceneName.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                ? sceneName
                : $"Assets/Scenes/{sceneName}.unity";
            return SceneUtility.GetBuildIndexByScenePath(path);
        }
    }
}
