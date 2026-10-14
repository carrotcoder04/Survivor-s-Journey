using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// <summary>
/// Builds a development Windows client for local multiplayer testing (ParrelSync or the smoke-test
/// driver). The dedicated server is built by Network.Photon.Editor.DedicatedServerBuild. Both use the
/// same enabled scene list, which Fusion's scene synchronization requires.
/// </summary>
public static class LocalTestBuilds
{
    private const string ClientOutput = "Builds/Client/SurvivorsClient.exe";

    [MenuItem("Build/Build Local Test Client (Windows 64, Development)")]
    public static void BuildClient()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ClientOutput));
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
            locationPathName = ClientOutput,
            target = BuildTarget.StandaloneWindows64,
            subtarget = (int)StandaloneBuildSubtarget.Player,
            options = BuildOptions.Development
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new BuildFailedException($"Client build failed: {report.summary.result}.");
    }
}
