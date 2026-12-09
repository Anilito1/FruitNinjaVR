// Builds du projet final, en batchmode (SwitchActiveBuildTarget fait planter l'éditeur ouvert) :
//   Unity -batchmode -quit -buildTarget Android            -projectPath . -executeMethod FruitNinjaTools.BuildTools.BuildQuest   [-buildOutput <dossier>] -logFile <log>
//   Unity -batchmode -quit -buildTarget StandaloneWindows64 -projectPath . -executeMethod FruitNinjaTools.BuildTools.BuildWindows [-buildOutput <dossier>] -logFile <log>
//   Unity -batchmode -quit -buildTarget StandaloneLinux64   -projectPath . -executeMethod FruitNinjaTools.BuildTools.BuildLinux   [-buildOutput <dossier>] -logFile <log>
// Le contenu Addressables de la plateforme est construit juste avant le joueur. La scène
// DemoTools n'entre que dans le build Linux (mode simulateur, sans XR : OpenXR ne vise que
// Windows et macOS en Standalone). L'APK est signé par keystore
// si FN_KEYSTORE est défini (alias FN_KEYALIAS, défaut fruitninjavr) ; mots de passe dans
// FN_KEYSTORE_PASS et FN_KEYALIAS_PASS (défaut : celui du keystore), hors dépôt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.Build;
using UnityEditor.Build.Content;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace FruitNinjaTools
{
    public static class BuildTools
    {
        [MenuItem("Tools/Fruit Ninja/Build Windows PCVR")]
        public static void BuildWindows() =>
            Build(BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, "Windows/FruitNinjaVR.exe", "PCVR", false);

        [MenuItem("Tools/Fruit Ninja/Build Quest (APK)")]
        public static void BuildQuest() =>
            Build(BuildTarget.Android, BuildTargetGroup.Android, "Quest/FruitNinjaVR_Quest.apk", "Quest", false);

        [MenuItem("Tools/Fruit Ninja/Build Linux (simulateur)")]
        public static void BuildLinux() =>
            Build(BuildTarget.StandaloneLinux64, BuildTargetGroup.Standalone, "Linux/FruitNinjaVR.x86_64", "PCVR", true);

        static void Build(BuildTarget target, BuildTargetGroup group, string relativeOutput, string content, bool withDemoTools)
        {
            string output = Path.Combine(OutputRoot(), relativeOutput);
            if (EditorUserBuildSettings.activeBuildTarget != target)
                EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);
            if (target == BuildTarget.Android)
            {
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC; // recommandé par Meta
                // L'export Gradle est incrémental : les bundles d'un ancien contenu y restaient et
                // partaient dans l'APK (non référencés par le catalogue). Unity réexporte le dossier.
                FileUtil.DeleteFileOrDirectory("Library/Bee/Android/Prj/IL2CPP/Gradle/unityLibrary/src/main/assets/aa");
            }

            var scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled && (withDemoTools || Path.GetFileNameWithoutExtension(s.path) != SceneBootstrap.DemoToolsScene))
                .Select(s => s.path).ToArray();
            var addressables = AddressableAssetSettingsDefaultObject.Settings;
            string previousContent = addressables.profileSettings.GetProfileName(addressables.activeProfileId);
            string keystore = target == BuildTarget.Android ? ApplyKeystore() : null;
            // OpenXR bloque les builds Linux : loaders XR retirés le temps du build, puis remis.
            var xrManager = target == BuildTarget.StandaloneLinux64
                ? XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(group)?.Manager : null;
            var xrLoaders = xrManager != null ? new List<XRLoader>(xrManager.activeLoaders) : null;
            xrManager?.TrySetLoaders(new List<XRLoader>());
            BuildReport report = null;
            try
            {
                if (AddressablesBuild.BuildContent(content))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(output));
                    report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = scenes,
                        locationPathName = output,
                        target = target,
                        targetGroup = group,
                        options = BuildOptions.None,
                    });
                }
            }
            finally
            {
                if (keystore != null) ClearKeystore();
                xrManager?.TrySetLoaders(xrLoaders);
                // Garde l'état versionné des groupes (IncludeInBuild, profil actif).
                if (previousContent == "PCVR" || previousContent == "Quest") AddressablesSetup.SetPlatform(previousContent);
            }
            if (report == null)
            {
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            var s = report.summary;
            var sb = new StringBuilder();
            sb.AppendLine($"Build {target} -> {output}");
            sb.AppendLine($"Résultat : {s.result} ; durée {s.totalTime:mm\\:ss} ; taille rapportée {s.totalSize} octets ; erreurs {s.totalErrors} ; warnings {s.totalWarnings}");
            sb.AppendLine($"Unity {Application.unityVersion}");
            for (int i = 0; i < scenes.Length; i++) sb.AppendLine($"Scène [{i}] {scenes[i]}");
            sb.AppendLine($"Contenu Addressables : {content}");
            if (target == BuildTarget.Android)
                sb.AppendLine(keystore != null ? $"Signature : keystore {Path.GetFileName(keystore)}" : "Signature : clé de debug (FN_KEYSTORE absent)");
            AppendSettings(sb, target, group);
            if (xrManager != null) sb.AppendLine("XR : aucun loader dans ce build (écran plat, mode simulateur)");

            sb.AppendLine("\nPlus gros assets du build (source, octets) :");
            foreach (var a in report.packedAssets.SelectMany(p => p.contents)
                         .GroupBy(c => c.sourceAssetPath).Select(g => (path: g.Key, size: g.Sum(c => (long)c.packedSize)))
                         .OrderByDescending(x => x.size).Take(25))
                sb.AppendLine($"  {a.size,10}  {a.path}");

            var player = report.packedAssets.SelectMany(p => p.contents).ToList();
            sb.AppendLine("\nTaille par type (données du joueur, octets) :");
            foreach (var t in player.GroupBy(c => c.type.Name).Select(g => (type: g.Key, size: g.Sum(c => (long)c.packedSize)))
                         .OrderByDescending(x => x.size).Take(12))
                sb.AppendLine($"  {t.size,10}  {t.type}");

            var bundled = ContentAssets(content, target);
            sb.AppendLine($"\nAssets du contenu Addressables {content} : {bundled.Count} (liste dans Logs/build-{target}-assets.tsv)");
            if (target == BuildTarget.Android)
            {
                // Le squelette humanoïde (Avatar) d'Armature.fbx est commun aux deux variantes de l'avatar.
                var pcvr = player.Where(c => c.type != typeof(Avatar)).Select(c => c.sourceAssetPath)
                    .Concat(bundled).Where(IsPcvrOnly).Distinct().ToList();
                sb.AppendLine(pcvr.Count == 0 ? "Contenu PCVR dans l'APK : aucun" : "Contenu PCVR dans l'APK : " + string.Join(", ", pcvr));
            }

            foreach (var step in report.steps)
                foreach (var m in step.messages.Where(m => m.type == LogType.Error || m.type == LogType.Exception))
                    sb.AppendLine($"ERREUR [{step.name}] {m.content}");

            Directory.CreateDirectory("Logs");
            File.WriteAllText($"Logs/build-{target}.txt", sb.ToString(), new UTF8Encoding(false));
            File.WriteAllLines($"Logs/build-{target}-assets.tsv",
                player.Select(c => $"joueur\t{c.packedSize}\t{c.type.Name}\t{c.sourceAssetPath}")
                      .Concat(bundled.Select(b => $"addressables\t\t\t{b}")), new UTF8Encoding(false));
            Debug.Log("[BuildTools]\n" + sb);
            if (Application.isBatchMode && s.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        // Assets PCVR seulement : variantes *_PCVR et modèles détaillés d'origine.
        static readonly string[] PcvrOnly =
        {
            "_PCVR", "Assets/Models/Environment/dojo mockup.fbx", "Assets/Models/Bomb/Bomb.fbx",
            "Assets/FruitNinja/Avatar/Models/Armature.fbx", "Assets/Models/Katana/Katana.fbx",
        };

        internal static bool IsPcvrOnly(string path) => PcvrOnly.Any(path.Contains);

        // Assets réellement embarqués par le contenu Addressables de la plateforme : dépendances
        // « joueur » des entrées, comme au build des bundles (une variante de prefab n'emporte que
        // ses références effectives, pas celles qu'elle surcharge dans sa base).
        static List<string> ContentAssets(string content, BuildTarget target)
        {
            var paths = new HashSet<string>();
            foreach (var g in AddressableAssetSettingsDefaultObject.Settings.groups.Where(g => g != null && g.name.EndsWith("_" + content)))
                foreach (var e in g.entries)
                {
                    var ids = ContentBuildInterface.GetPlayerObjectIdentifiersInAsset(new GUID(e.guid), target);
                    foreach (var d in ContentBuildInterface.GetPlayerDependenciesForObjects(ids, target, null))
                        paths.Add(AssetDatabase.GUIDToAssetPath(d.guid.ToString()));
                    paths.Add(e.AssetPath);
                }
            return paths.Where(p => p.StartsWith("Assets/")).OrderBy(p => p).ToList();
        }

        // Dossier de sortie : -buildOutput <dossier> (hors dépôt), sinon Builds/ (ignoré par git).
        static string OutputRoot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-buildOutput");
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : "Builds";
        }

        // Signature de l'APK (cours 1, d13). Rien n'est écrit dans ProjectSettings : les
        // réglages sont remis à zéro après le build.
        static string ApplyKeystore()
        {
            string path = Environment.GetEnvironmentVariable("FN_KEYSTORE");
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogWarning("[BuildTools] FN_KEYSTORE absent : APK signé avec la clé de debug.");
                return null;
            }
            string storePass = Environment.GetEnvironmentVariable("FN_KEYSTORE_PASS");
            if (string.IsNullOrEmpty(storePass))
                throw new BuildFailedException("FN_KEYSTORE défini sans FN_KEYSTORE_PASS.");
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = path;
            PlayerSettings.Android.keystorePass = storePass;
            PlayerSettings.Android.keyaliasName = Environment.GetEnvironmentVariable("FN_KEYALIAS") ?? "fruitninjavr";
            PlayerSettings.Android.keyaliasPass = Environment.GetEnvironmentVariable("FN_KEYALIAS_PASS") ?? storePass;
            return path;
        }

        static void ClearKeystore()
        {
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.Android.keystoreName = "";
            PlayerSettings.Android.keystorePass = "";
            PlayerSettings.Android.keyaliasName = "";
            PlayerSettings.Android.keyaliasPass = "";
        }

        static void AppendSettings(StringBuilder sb, BuildTarget target, BuildTargetGroup group)
        {
            var named = NamedBuildTarget.FromBuildTargetGroup(group);
            sb.AppendLine($"Produit : {PlayerSettings.companyName} / {PlayerSettings.productName} {PlayerSettings.bundleVersion}, id {PlayerSettings.GetApplicationIdentifier(named)}");
            sb.AppendLine($"Scripting backend : {PlayerSettings.GetScriptingBackend(named)} ; stripping : {PlayerSettings.GetManagedStrippingLevel(named)} ; API .NET : {PlayerSettings.GetApiCompatibilityLevel(named)}");
            sb.AppendLine($"Graphics APIs : {string.Join(", ", PlayerSettings.GetGraphicsAPIs(target))} (auto : {PlayerSettings.GetUseDefaultGraphicsAPIs(target)}) ; espace couleur : {PlayerSettings.colorSpace}");
            // Niveaux de qualité inclus pour la plateforme (pas celui de l'éditeur) et leurs RP assets.
            QualitySettings.GetRenderPipelineAssetsForPlatform<UnityEngine.Rendering.RenderPipelineAsset>(group.ToString(), out var pipelines);
            var levels = QualitySettings.GetActiveQualityLevelsForPlatform(group.ToString()).Select(i => QualitySettings.names[i]);
            sb.AppendLine($"Qualité de la plateforme : {string.Join(", ", levels)} ; RP : {string.Join(", ", pipelines.Select(p => p != null ? p.name : UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline?.name))}");
            if (target == BuildTarget.Android)
            {
                sb.AppendLine($"Android : min API {PlayerSettings.Android.minSdkVersion}, cible {PlayerSettings.Android.targetSdkVersion}, archi {PlayerSettings.Android.targetArchitectures}, installation {PlayerSettings.Android.preferredInstallLocation}");
                sb.AppendLine($"Compression des textures : {string.Join(", ", PlayerSettings.Android.textureCompressionFormats)} (sous-cible {EditorUserBuildSettings.androidBuildSubtarget}) ; multithread rendering : {PlayerSettings.GetMobileMTRendering(named)} ; compression APK : {EditorUserBuildSettings.androidBuildType}");
            }
            else
            {
                sb.AppendLine($"Architecture : {target} ; fenêtre : {PlayerSettings.fullScreenMode} {PlayerSettings.defaultScreenWidth}x{PlayerSettings.defaultScreenHeight}");
            }
            var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(group);
            sb.AppendLine($"XR : init au démarrage {xr?.InitManagerOnStart} ; loaders {string.Join(", ", xr?.Manager?.activeLoaders.Select(l => l.name) ?? new string[0])}");
            var oxr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            sb.AppendLine($"OpenXR : rendu {oxr.renderMode} ; features actives : {string.Join(", ", oxr.GetFeatures().Where(f => f.enabled).Select(f => f.GetType().Name))}");
        }
    }
}
