using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Network.Photon.Editor
{
    /// <summary>
    /// Builds the existing scenes as a Windows headless dedicated-server executable.
    /// </summary>
    public static class DedicatedServerBuild
    {
        private const string OutputDirectory = "Builds/DedicatedServer";
        private const string ExecutableName = "SurvivorsDedicatedServer.exe";
        private const string HomeScenePath = "Assets/Scenes/Home.unity";

        [MenuItem("Build/Build Dedicated Server (Windows 64)")]
        public static void BuildWindows64()
        {
            BuildWindows64Internal();
        }

        private static void BuildWindows64Internal()
        {
            Directory.CreateDirectory(OutputDirectory);
            string[] enabledScenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();
            if (!enabledScenes.Contains(HomeScenePath))
                throw new BuildFailedException($"Dedicated server requires {HomeScenePath} in Build Settings.");

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                // Fusion scene synchronization uses the shared build index. The
                // dedicated-server build must preserve the exact client order.
                scenes = enabledScenes,
                locationPathName = Path.Combine(OutputDirectory, ExecutableName),
                target = BuildTarget.StandaloneWindows64,
                subtarget = (int)StandaloneBuildSubtarget.Server
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Dedicated server build failed: {report.summary.result}.");
        }
    }
}
