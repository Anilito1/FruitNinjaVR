// Mesures du lot « scène Quest-ready » (M4, M5 du cadrage), sans casque, en Play Mode éditeur.
// La cible de build active choisit les variantes (Android = Quest) ; -measureQuality choisit le
// niveau de qualité, donc le RP asset (PC = PC_RPAsset, Mobile = Mobile_RPAsset, profil Quest).
// Vue fixe : caméra du rig à 1,6 m, regard vers l'avant, une bombe posée à 1,2 m.
//   Unity -batchmode -buildTarget Android -projectPath . -executeMethod FruitNinjaTools.QuestReadyMeasure.Run
//         -measureQuality Mobile -measureOut <fichier> -logFile <log>   (sans -quit ni -nographics)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FruitNinjaTools
{
    [InitializeOnLoad]
    public static class QuestReadyMeasure
    {
        const string StateKey = "FruitNinja.QuestReadyMeasure";
        const string OutKey = "FruitNinja.QuestReadyMeasure.Out";
        const string BombPrefab = "Assets/Prefabs/Bombs/Bomb.prefab";
        const int Width = 2064, Height = 2208; // un œil de Quest 3
        const int WarmupFrames = 20, Frames = 30;
        static readonly string[] Counters = { "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Triangles Count", "Vertices Count" };

        static int frame;
        static double start;
        static Camera cam;
        static RenderTexture target;
        static ProfilerRecorder[] recorders;
        static List<long>[] samples;

        static QuestReadyMeasure()
        {
            if (SessionState.GetBool(StateKey, false)) EditorApplication.update += Tick;
        }

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string quality = Arg(args, "-measureQuality") ?? "Mobile";
            int level = Array.IndexOf(QualitySettings.names, quality);
            if (level < 0) { Fail("niveau de qualité inconnu : " + quality); return; }
            QualitySettings.SetQualityLevel(level, true);
            SessionState.SetString(OutKey, Arg(args, "-measureOut") ?? "Logs/quest-ready-measure.txt");
            SessionState.SetBool(StateKey, true);
            EditorSceneManager.OpenScene("Assets/Scenes/MainXRScene.unity", OpenSceneMode.Single);
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (start == 0) start = EditorApplication.timeSinceStartup;
            if (cam == null)
            {
                bool ready = SceneBootstrap.ScenesReady && AssetLoader.Instance != null && AssetLoader.Instance.IsReady;
                if (!ready)
                {
                    if (EditorApplication.timeSinceStartup - start > 90) Fail("scènes ou préchargement non prêts après 90 s");
                    return;
                }
                Setup();
                return;
            }

            frame++;
            if (frame > WarmupFrames)
                for (int i = 0; i < recorders.Length; i++) samples[i].Add(recorders[i].LastValue);
            if (frame < WarmupFrames + Frames) { cam.Render(); return; }
            Finish();
        }

        static void Setup()
        {
            var rig = GameObject.Find("XRRig").transform;
            cam = GameObject.Find("XRRig/Camera Offset/Main Camera").GetComponent<Camera>();
            foreach (var b in cam.GetComponents<Behaviour>())
                if (b.GetType().Name.Contains("TrackedPoseDriver")) b.enabled = false;
            cam.transform.SetPositionAndRotation(rig.position + Vector3.up * 1.6f, Quaternion.LookRotation(rig.forward, Vector3.up));

            var bomb = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(BombPrefab));
            bomb.name = "Bomb_Measure";
            bomb.transform.position = cam.transform.position + rig.forward * 1.2f + Vector3.down * 0.2f;
            foreach (var rb in bomb.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
            foreach (var c in bomb.GetComponentsInChildren<BombController>()) c.enabled = false;

            target = new RenderTexture(Width, Height, 24);
            cam.targetTexture = target;
            recorders = Counters.Select(c => ProfilerRecorder.StartNew(ProfilerCategory.Render, c)).ToArray();
            samples = Counters.Select(_ => new List<long>()).ToArray();
            cam.Render();
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(StateKey, false);
            var sb = new StringBuilder();
            sb.AppendLine($"# Mesure Quest-ready ; éditeur Linux, sans casque ; {DateTime.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine($"cible;{EditorUserBuildSettings.activeBuildTarget}");
            sb.AppendLine($"label;{AssetLoader.PlatformLabel}");
            sb.AppendLine($"qualité;{QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            sb.AppendLine($"rp_asset;{QualitySettings.renderPipeline?.name}");
            sb.AppendLine($"api;{SystemInfo.graphicsDeviceType}");
            sb.AppendLine($"rendu;{Width}x{Height} (un œil Quest 3), {Frames} images, médiane");
            sb.AppendLine($"repli_addressables;{AssetLoader.Instance.UsedFallback}");
            for (int i = 0; i < Counters.Length; i++)
                sb.AppendLine($"{Counters[i]};{Median(samples[i])}");

            var frustum = GeometryUtility.CalculateFrustumPlanes(cam);
            var renderers = AllRenderers().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToList();
            var visible = renderers.Where(r => GeometryUtility.TestPlanesAABB(frustum, r.bounds)).ToList();
            sb.AppendLine($"renderers_actifs;{renderers.Count}");
            sb.AppendLine($"renderers_dans_le_champ;{visible.Count}");
            sb.AppendLine($"materiaux_distincts_dans_le_champ;{visible.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().Count()}");
            sb.AppendLine($"shaders_distincts_dans_le_champ;{visible.SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.shader).Distinct().Count()}");
            sb.AppendLine($"triangles_maillages_dans_le_champ;{visible.Sum(Triangles)}");

            AppendAsset(sb, "dojo", renderers.Where(r => Root(r) == "Dojo"));
            AppendAsset(sb, "bombe", renderers.Where(r => Root(r) == "Bomb_Measure"));
            AppendAsset(sb, "avatar_joueur", renderers.Where(r => Root(r) == "PlayerAvatar"));
            AppendAsset(sb, "avatar_ghost", renderers.Where(r => Root(r) == "GhostAvatar"));

            var textures = renderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct()
                .SelectMany(TexturesOf).Concat(RenderSettings.skybox != null ? TexturesOf(RenderSettings.skybox) : Enumerable.Empty<Texture>())
                .Distinct().Select(t => (tex: t, size: StorageSize(t))).OrderByDescending(x => x.size).ToList();
            sb.AppendLine($"textures_scene;{textures.Count}");
            sb.AppendLine($"textures_scene_octets;{textures.Sum(x => x.size)}");
            foreach (var (tex, size) in textures.Take(12))
                sb.AppendLine($"texture;{size};{tex.width}x{tex.height};{tex.graphicsFormat};{AssetDatabase.GetAssetPath(tex)}");

            string outPath = SessionState.GetString(OutKey, "Logs/quest-ready-measure.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[QuestReadyMeasure]\n" + sb);
            foreach (var r in recorders) r.Dispose();
            cam.targetTexture = null;
            target.Release();
            bool rendered = samples[0].Any(v => v > 0);
            if (!rendered) Debug.LogError("[QuestReadyMeasure] compteurs de rendu nuls");
            EditorApplication.Exit(rendered ? 0 : 1);
        }

        static void AppendAsset(StringBuilder sb, string name, IEnumerable<Renderer> renderers)
        {
            var list = renderers.ToList();
            var materials = list.SelectMany(r => r.sharedMaterials).Where(m => m != null).ToList();
            int submeshes = list.Sum(r => Mesh(r) != null ? Mesh(r).subMeshCount : 0);
            sb.AppendLine($"{name};renderers {list.Count};sous-meshes {submeshes};emplacements matériau {materials.Count};" +
                          $"matériaux distincts {materials.Distinct().Count()};triangles {list.Sum(Triangles)};" +
                          $"meshes {string.Join(" ", list.Select(r => Mesh(r)).Where(m => m != null).Select(m => m.name).Distinct())}");
        }

        static IEnumerable<Renderer> AllRenderers()
        {
            for (int s = 0; s < SceneManager.sceneCount; s++)
                foreach (var root in SceneManager.GetSceneAt(s).GetRootGameObjects())
                    foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                        yield return r;
        }

        static string Root(Renderer r) => r.transform.root.name;

        static Mesh Mesh(Renderer r) => r is SkinnedMeshRenderer s ? s.sharedMesh
            : r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;

        static long Triangles(Renderer r)
        {
            var m = Mesh(r);
            if (m == null) return 0;
            long n = 0;
            for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3;
            return n;
        }

        static IEnumerable<Texture> TexturesOf(Material m) =>
            m.GetTexturePropertyNameIDs().Select(m.GetTexture).Where(t => t != null);

        // Taille stockée pour la cible active (format compressé de la plateforme), comme l'inspecteur.
        static long StorageSize(Texture t)
        {
            var method = typeof(Editor).Assembly.GetType("UnityEditor.TextureUtil")?
                .GetMethod("GetStorageMemorySizeLong", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return method != null ? (long)method.Invoke(null, new object[] { t }) : UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
        }

        static long Median(List<long> values)
        {
            if (values.Count == 0) return 0;
            var sorted = values.OrderBy(v => v).ToList();
            return sorted[sorted.Count / 2];
        }

        static string Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        static void Fail(string message)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(StateKey, false);
            Debug.LogError("[QuestReadyMeasure] ÉCHEC : " + message);
            EditorApplication.Exit(1);
        }
    }
}
