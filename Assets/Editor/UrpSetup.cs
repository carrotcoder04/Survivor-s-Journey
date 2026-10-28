using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Creates a URP asset and assigns it to Graphics + every Quality level.
/// Runs automatically once when no render pipeline is assigned (Stylized Grass Shader needs URP).
/// </summary>
[InitializeOnLoad]
public static class UrpSetup
{
    private const string Folder = "Assets/Settings";
    private const string PipelinePath = Folder + "/URP-Asset.asset";
    private const string RendererPath = Folder + "/URP-Renderer.asset";
    private const string PostProcessDataPath = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

    static UrpSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (GraphicsSettings.defaultRenderPipeline == null) Setup();
        };
    }

    [MenuItem("Tools/Rendering/Setup URP")]
    public static void Setup()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Settings");

        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
        if (pipeline == null)
        {
            var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            rendererData.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessDataPath);
            AssetDatabase.CreateAsset(rendererData, RendererPath);

            pipeline = UniversalRenderPipelineAsset.Create(rendererData);
            AssetDatabase.CreateAsset(pipeline, PipelinePath);
        }

        GraphicsSettings.defaultRenderPipeline = pipeline;

        int current = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = pipeline;
        }
        QualitySettings.SetQualityLevel(current, false);

        AssetDatabase.SaveAssets();
        Debug.Log($"[UrpSetup] URP assigned: {PipelinePath}");
    }
}
