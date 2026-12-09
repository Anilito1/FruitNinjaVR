// L1c : variantes de shaders inutiles sur Quest. Les renderers URP du build Android n'ont pas de
// post-process (Mobile_Renderer sans PostProcessData) : URP ne crée alors aucune passe de
// post-process, mais compile quand même UberPost, FinalPost, LensFlare... (plus de 1 000 variantes).
// Elles sont retirées du build Android tant qu'aucun renderer Android n'active le post-process.
// TrimGraphicsSettings (une fois) : shaders du pipeline intégré (deferred, ombres écran, halo...)
// et décodage vidéo, inutiles sous URP sans VideoPlayer, retirés de toutes les plateformes.
//   Unity -batchmode -quit -projectPath . -executeMethod FruitNinjaTools.StripUnusedQuestShaders.TrimGraphicsSettings -logFile <log>
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FruitNinjaTools
{
    public class StripUnusedQuestShaders : IPreprocessBuildWithReport, IPreprocessShaders
    {
        const string PostProcessDataPath = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

        static HashSet<Shader> stripped = new HashSet<Shader>();
        static int variants;

        public int callbackOrder => 100; // après les strippers URP

        static readonly BuiltinShaderType[] BuiltinPipelineOnly =
        {
            BuiltinShaderType.DeferredShading, BuiltinShaderType.DeferredReflections, BuiltinShaderType.ScreenSpaceShadows,
            BuiltinShaderType.DepthNormals, BuiltinShaderType.MotionVectors, BuiltinShaderType.LightHalo, BuiltinShaderType.LensFlare,
        };

        public static void TrimGraphicsSettings()
        {
            foreach (var type in BuiltinPipelineOnly) GraphicsSettings.SetShaderMode(type, BuiltinShaderMode.Disabled);
            GraphicsSettings.videoShadersIncludeMode = VideoShadersIncludeMode.Never;
            AssetDatabase.SaveAssets();
            Debug.Log($"[StripUnusedQuestShaders] GraphicsSettings : {BuiltinPipelineOnly.Length} shaders du pipeline intégré désactivés, shaders vidéo exclus");
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            stripped.Clear();
            variants = 0;
            if (report.summary.platform != BuildTarget.Android) return;
            QualitySettings.GetRenderPipelineAssetsForPlatform<UniversalRenderPipelineAsset>("Android", out var assets);
            var renderers = assets.SelectMany(a => a.rendererDataList.ToArray()).ToList();
            if (renderers.Any(r => r is not UniversalRendererData data || data.postProcessData != null))
            {
                Debug.Log("[StripUnusedQuestShaders] Post-process actif sur un renderer Android : shaders gardés");
                return;
            }
            var postProcess = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessDataPath);
            stripped = typeof(PostProcessData.ShaderResources).GetFields()
                .Where(f => f.FieldType == typeof(Shader))
                .Select(f => (Shader)f.GetValue(postProcess.shaders))
                .Where(s => s != null)
                .ToHashSet();
            Debug.Log($"[StripUnusedQuestShaders] {renderers.Count} renderer(s) Android sans post-process : {stripped.Count} shaders de post-process retirés");
        }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android || !stripped.Contains(shader)) return;
            variants += data.Count;
            data.Clear();
        }

        // Bilan dans le log du build (le compte de variantes compilées est lu dans ce même log). La liste
        // est vidée pour que le contenu Addressables du build suivant ne soit pas filtré avec elle.
        [UnityEditor.Callbacks.PostProcessBuild]
        static void Report(BuildTarget target, string path)
        {
            if (target == BuildTarget.Android && stripped.Count > 0)
                Debug.Log($"[StripUnusedQuestShaders] {variants} variantes de post-process retirées du build Android");
            stripped.Clear();
        }
    }
}
