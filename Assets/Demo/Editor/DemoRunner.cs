// Démos sans casque en batchmode éditeur : ouvre MainXRScene, lance le Play Mode et attend que
// DemoDirector (scène DemoTools) ait joué les démos demandées.
//   Unity -batchmode -projectPath . -executeMethod FruitNinjaTools.DemoRunner.Run
//         -demo <id|all> -demoOut <dossier> [-demoFrames] -logFile <log>   (sans -quit ni -nographics)
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FruitNinjaTools
{
    [InitializeOnLoad]
    public static class DemoRunner
    {
        const string StateKey = "FruitNinja.DemoRunner";
        const double Timeout = 900; // s
        static double start;

        static DemoRunner()
        {
            if (SessionState.GetBool(StateKey, false)) EditorApplication.update += Tick;
        }

        public static void Run()
        {
            SessionState.SetBool(StateKey, true);
            EditorSceneManager.OpenScene("Assets/Scenes/MainXRScene.unity", OpenSceneMode.Single);
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (start == 0) start = EditorApplication.timeSinceStartup;
            bool timedOut = EditorApplication.timeSinceStartup - start > Timeout;
            if (!DemoDirector.Finished && !timedOut) return;
            if (timedOut) Debug.LogError($"[Demo] Démos non terminées après {Timeout} s");
            EditorApplication.update -= Tick;
            SessionState.SetBool(StateKey, false);
            EditorApplication.Exit(DemoDirector.Failed || timedOut ? 1 : 0);
        }
    }
}
