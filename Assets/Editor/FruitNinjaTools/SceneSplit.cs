// Scènes additives du projet final (cours 1, d27 ; cours 0, d23 « éviter de modifier la même scène »).
//   Split : la scène unique (renommée MainXRScene) est copiée en EnvironmentScene, InteractionScene
//           et DemoTools ; chaque scène ne garde que ses racines. Les références sérialisées entre
//           objets de scène sont relevées avant et après : aucune ne doit se perdre.
//   CheckPlayMode : entre en Play depuis MainXRScene seule et vérifie le chargement additif.
//   Unity -batchmode -quit -projectPath . -executeMethod FruitNinjaTools.SceneSplit.Split -logFile <log>
//   Unity -batchmode -projectPath . -executeMethod FruitNinjaTools.SceneSplit.CheckPlayMode -logFile <log>  (sans -quit)
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FruitNinjaTools
{
    [InitializeOnLoad]
    public static class SceneSplit
    {
        const string Dir = "Assets/Scenes/";
        const string MainScene = Dir + "MainXRScene.unity";

        // Le groupe joueur (26 références sérialisées + UIManager -> XRRig) reste entier.
        static readonly (string path, string[] roots)[] Layout =
        {
            (MainScene, new[] { "GameManager", "PoolManager", "Fruit Spawner", "SlicingManager", "GameFX", "AssetLoader",
                                "AudioManager", "DestroyFloor", "FX_BombFlashQuad", "EventSystem", "SceneBootstrap",
                                "Bomb_Test", "Debug_BombTester" }), // bombe de test S7 : son flash est FX_BombFlashQuad
            (Dir + SceneBootstrap.EnvironmentScene + ".unity", new[] { "Dojo", "Directional Light", "Global Volume" }),
            (Dir + SceneBootstrap.InteractionScene + ".unity", new[] { "XRRig", "XR Interaction Manager", "PlayerAvatar",
                                "GhostAvatar", "GhostRig", "GestureTools", "UIManager" }),
            (Dir + SceneBootstrap.DemoToolsScene + ".unity", new string[0]), // remplie par le lot démo
        };

        public static EditorBuildSettingsScene[] BuildScenes() =>
            Layout.Select(l => new EditorBuildSettingsScene(l.path, true)).ToArray();

        [MenuItem("Tools/Fruit Ninja/Ouvrir les scènes additives")]
        public static void OpenAll()
        {
            EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            foreach (var (path, _) in Layout.Skip(1))
                EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(SceneManager.GetSceneByPath(Layout[1].path));
        }

        public static void Split()
        {
            var main = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            var mapped = Layout.SelectMany(l => l.roots).ToList();
            var unmapped = main.GetRootGameObjects().Select(g => g.name).Where(n => !mapped.Contains(n)).ToList();
            if (unmapped.Count > 0) { Fail("racines sans scène : " + string.Join(", ", unmapped)); return; }

            foreach (var (path, _) in Layout.Skip(1))
                if (File.Exists(path)) { Fail("déjà découpée : " + path + " existe"); return; }

            var before = CollectReferences();
            int missingBefore = CountMissingScripts();
            foreach (var (path, _) in Layout.Skip(1))
                if (!AssetDatabase.CopyAsset(MainScene, path)) { Fail("copie impossible vers " + path); return; }

            foreach (var (path, roots) in Layout)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                foreach (var go in scene.GetRootGameObjects())
                    if (!roots.Contains(go.name)) Object.DestroyImmediate(go);
                if (path == MainScene) new GameObject("SceneBootstrap", typeof(SceneBootstrap));
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            EditorBuildSettings.scenes = BuildScenes();
            AssetDatabase.SaveAssets();

            OpenAll();
            var after = CollectReferences();
            int missingAfter = CountMissingScripts();
            var lost = before.Except(after).ToList();
            foreach (var r in lost) Debug.LogError("[SceneSplit] Référence perdue : " + r);
            Debug.Log($"[SceneSplit] Références entre objets de scène : avant {before.Count}, après {after.Count}, perdues {lost.Count} ; " +
                      $"scripts manquants avant {missingBefore}, après {missingAfter}");
            if (lost.Count > 0 || missingAfter > missingBefore) Fail("découpage incomplet");
        }

        // Clés indépendantes de la scène : chemin hiérarchique (avec index frère) + composant + propriété.
        static HashSet<string> CollectReferences()
        {
            var set = new HashSet<string>();
            for (int s = 0; s < SceneManager.sceneCount; s++)
                foreach (var root in SceneManager.GetSceneAt(s).GetRootGameObjects())
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    {
                        var comps = t.GetComponents<Component>();
                        for (int c = 0; c < comps.Length; c++)
                        {
                            if (comps[c] == null) continue;
                            var it = new SerializedObject(comps[c]).GetIterator();
                            while (it.Next(true))
                            {
                                if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                                var target = it.objectReferenceValue;
                                if (target == null || EditorUtility.IsPersistent(target)) continue;
                                set.Add($"{PathOf(t)} {comps[c].GetType().Name}#{c}.{it.propertyPath} -> {TargetOf(target)}");
                            }
                        }
                    }
            return set;
        }

        static string TargetOf(Object target) => target switch
        {
            GameObject go => PathOf(go.transform),
            Component c => PathOf(c.transform) + ":" + c.GetType().Name,
            _ => target.GetType().Name + ":" + target.name,
        };

        static string PathOf(Transform t) =>
            t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name + "[" + t.GetSiblingIndex() + "]";

        static int CountMissingScripts()
        {
            int n = 0;
            for (int s = 0; s < SceneManager.sceneCount; s++)
                foreach (var root in SceneManager.GetSceneAt(s).GetRootGameObjects())
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        n += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
            return n;
        }

        static void Fail(string message)
        {
            Debug.LogError("[SceneSplit] ÉCHEC : " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }

        // ---- Contrôle en Play Mode (batchmode) ----
        const string CheckKey = "FruitNinja.SceneSplit.Check";
        const double CheckTimeout = 60;
        static double checkStart;

        static SceneSplit()
        {
            if (SessionState.GetBool(CheckKey, false)) EditorApplication.update += CheckTick;
        }

        public static void CheckPlayMode()
        {
            EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            SessionState.SetBool(CheckKey, true);
            EditorApplication.update += CheckTick;
            EditorApplication.EnterPlaymode();
        }

        static void CheckTick()
        {
            if (!EditorApplication.isPlaying) return;
            if (checkStart == 0) checkStart = EditorApplication.timeSinceStartup;
            bool ready = SceneBootstrap.ScenesReady && AssetLoader.Instance != null && AssetLoader.Instance.IsReady
                         && UIManager.Instance != null;
            if (!ready && EditorApplication.timeSinceStartup - checkStart < CheckTimeout) return;
            EditorApplication.update -= CheckTick;
            SessionState.SetBool(CheckKey, false);

            var errors = new List<string>();
            var loaded = Enumerable.Range(0, SceneManager.sceneCount).Select(i => SceneManager.GetSceneAt(i).name).ToList();
            foreach (var (path, _) in Layout)
                if (!loaded.Contains(Path.GetFileNameWithoutExtension(path))) errors.Add("scène non chargée : " + path);
            if (SceneManager.GetActiveScene().name != SceneBootstrap.EnvironmentScene)
                errors.Add("scène active : " + SceneManager.GetActiveScene().name);
            if (!ready) errors.Add("préchargement ou UI non prêts après " + CheckTimeout + " s");
            if (AssetLoader.Instance != null && AssetLoader.Instance.UsedFallback)
                errors.Add("repli Addressables : " + AssetLoader.Instance.LastError);
            if (UIManager.Instance != null && UIManager.Instance.gameObject.scene.name != SceneBootstrap.InteractionScene)
                errors.Add("UIManager hors d'InteractionScene : " + UIManager.Instance.gameObject.scene.name);
            if (GameManager.Instance == null || GameManager.Instance.gameObject.scene.name != "MainXRScene")
                errors.Add("GameManager absent de MainXRScene");
            int missing = CountMissingScripts();
            if (missing > 0) errors.Add(missing + " scripts manquants");

            foreach (var e in errors) Debug.LogError("[SceneCheck] " + e);
            Debug.Log($"[SceneCheck] {(errors.Count == 0 ? "OK" : "ÉCHEC")} : scènes {string.Join(", ", loaded)} ; " +
                      $"active {SceneManager.GetActiveScene().name} ; label {AssetLoader.PlatformLabel}");
            EditorApplication.Exit(errors.Count == 0 ? 0 : 1);
        }
    }
}
