// Bonus A1 : banc de la dissolution (DissolveBench) en Play Mode, dans une scène vide.
//   Unity -batchmode -projectPath . -executeMethod FruitNinjaTools.DissolveMeasure.Run
//         -measureOut <fichier> -logFile <log>   (sans -quit)
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FruitNinjaTools
{
    [InitializeOnLoad]
    public static class DissolveMeasure
    {
        const string StateKey = "FruitNinja.DissolveMeasure";
        const string MaterialPath = "Assets/Materials/Part3/M_FruitPiece_Dissolve.mat";
        const double Timeout = 300; // s
        static double start;

        static DissolveMeasure()
        {
            if (SessionState.GetBool(StateKey, false)) EditorApplication.update += Tick;
        }

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-measureOut");
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var bench = new GameObject("Dissolve Bench").AddComponent<DissolveBench>();
            bench.material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            bench.outPath = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Logs/dissolve-bench.txt";
            SessionState.SetBool(StateKey, true);
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (start == 0) start = EditorApplication.timeSinceStartup;
            bool timedOut = EditorApplication.timeSinceStartup - start > Timeout;
            if (!DissolveBench.Done && !timedOut) return;
            if (timedOut) Debug.LogError($"[DissolveBench] Banc non terminé après {Timeout} s");
            EditorApplication.update -= Tick;
            SessionState.SetBool(StateKey, false);
            EditorApplication.Exit(DissolveBench.Failed || timedOut ? 1 : 0);
        }
    }
}
