using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;

// Banc des chemins chauds (lot L3). Lance la vraie scène (MainXRScene + scènes additives) en
// Play Mode, avec BenchMode (-bench …) qui joue les parties toutes seules, et relit le Profiler
// frame par frame pendant le jeu : GC Alloc et temps de la PlayerLoop, des scripts et de la
// physique. Le coût propre du banc (BenchMode.Update, sondes BenchMode.Probe, ce pilote) est
// retranché. Le Profiler ne garde que les dernières frames : elles sont relues au fil de l'eau.
//
// Batchmode : -executeMethod HotPathBench.Run -hotBenchOut <dossier> -hotBenchLabel <nom>
//             -bench -benchNoQuit -benchDuration <s> -benchParts <n> -benchOut <dossier>/bench-<nom>.json
//             [-hotBenchPause <frames>] : test de pause au premier bullet-time (A4)
public static class HotPathBench
{
    const string ScenePath = "Assets/Scenes/MainXRScene.unity";
    const string PendingKey = "HotPathBench.Pending";
    const string OutKey = "HotPathBench.Out";
    const string LabelKey = "HotPathBench.Label";
    const string PauseKey = "HotPathBench.Pause";
    const int SnapshotAfterInGameFrames = 1500;

    static readonly string[] BenchOwned = { "BenchMode.Update()", "BenchMode.Probe", "HotPathBenchDriver" };

    class FrameStats
    {
        public int frame;
        public bool inGame, bulletTime;
        public int physicsSteps;
        public float playerLoopMs, scriptsMs, physicsMs, benchMs;
        public float gcPlayerLoop, gcBench, gcPoolGet;
    }

    static readonly List<FrameStats> frames = new List<FrameStats>();
    static readonly Dictionary<string, double> gcByPath = new Dictionary<string, double>();
    static int nextFrame = -1, missedFrames, inGameFrames;
    static bool snapshotSaved, finishing;
    static double endTime;

    public static void Run()
    {
        SessionState.SetBool(PendingKey, true);
        SessionState.SetString(OutKey, Arg("-hotBenchOut", Path.GetFullPath("HotPathBenchResults")));
        SessionState.SetString(LabelKey, Arg("-hotBenchLabel", "run"));
        SessionState.SetInt(PauseKey, int.Parse(Arg("-hotBenchPause", "0")));
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Hook()
    {
        if (!SessionState.GetBool(PendingKey, false)) return;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        SessionState.SetBool(PendingKey, false);
        HotPathBenchDriver.PauseFrames = SessionState.GetInt(PauseKey, 0);
        new GameObject("HotPathBenchDriver").AddComponent<HotPathBenchDriver>();
        ProfilerDriver.ClearAllFrames();
        ProfilerDriver.profileEditor = false;
        ProfilerDriver.enabled = true;
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        try
        {
            ReadNewFrames();
            if (finishing)
            {
                if (EditorApplication.timeSinceStartup >= endTime) Finish();
                return;
            }
            var bench = UnityEngine.Object.FindFirstObjectByType<BenchMode>();
            if (bench == null) return;
            var phase = typeof(BenchMode).GetField("phase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if ((string)phase.GetValue(bench) != "end") return;
            finishing = true;
            endTime = EditorApplication.timeSinceStartup + 1.0; // laisse arriver les dernières frames
            // Fin du contexte : libération dans l'ordre (instances, handles, UnloadUnusedAssets).
            var loader = AssetLoader.Instance;
            if (loader != null) loader.StartCoroutine(loader.ReleaseAll());
        }
        catch (Exception e) { Fail(e); }
    }

    static void ReadNewFrames()
    {
        int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
        if (last < 0) return;
        if (nextFrame < 0) nextFrame = first;
        if (nextFrame < first) { missedFrames += first - nextFrame; nextFrame = first; }
        for (; nextFrame <= last; nextFrame++)
        {
            using (var view = ProfilerDriver.GetHierarchyFrameDataView(nextFrame, 0,
                       HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                       HierarchyFrameDataView.columnGcMemory, false))
            {
                if (!view.valid) continue;
                var stats = Analyse(view, nextFrame);
                if (stats == null) continue;
                frames.Add(stats);
                if (stats.inGame) inGameFrames++;
            }
        }
        if (!snapshotSaved && inGameFrames >= SnapshotAfterInGameFrames)
        {
            snapshotSaved = true;
            ProfilerDriver.SaveProfile(Path.Combine(OutDir(), "profiler-" + Label() + ".data"));
        }
    }

    static FrameStats Analyse(HierarchyFrameDataView view, int frame)
    {
        var children = new List<int>();
        view.GetItemChildren(view.GetRootItemID(), children);
        int playerLoop = children.FirstOrDefault(c => view.GetItemName(c) == "PlayerLoop");
        if (playerLoop == 0) return null;

        var s = new FrameStats { frame = frame };
        s.playerLoopMs = Ms(view, playerLoop);
        s.gcPlayerLoop = Gc(view, playerLoop);
        s.inGame = Contains(view, playerLoop, HotPathBenchDriver.InGameMarkerName);
        s.bulletTime = Contains(view, playerLoop, HotPathBenchDriver.BulletTimeMarkerName);

        SumPhases(view, playerLoop, s);
        Walk(view, playerLoop, "", s);
        s.scriptsMs -= s.benchMs;
        return s;
    }

    // Phases de la PlayerLoop (sous UpdateScene en éditeur) : scripts et physique, inclusifs.
    static void SumPhases(HierarchyFrameDataView view, int id, FrameStats s)
    {
        var children = new List<int>();
        view.GetItemChildren(id, children);
        foreach (int c in children)
        {
            string name = view.GetItemName(c);
            if (name.Contains("ScriptRun")) s.scriptsMs += Ms(view, c);
            else if (name == "FixedUpdate.PhysicsFixedUpdate")
            {
                s.physicsMs += Ms(view, c);
                s.physicsSteps += (int)view.GetItemColumnDataAsFloat(c, HierarchyFrameDataView.columnCalls);
            }
            else if (name == "UpdateScene") SumPhases(view, c, s);
        }
    }

    // GC propre (inclusif moins enfants) par chemin, hors sous-arbres du banc, frames de jeu seulement.
    static void Walk(HierarchyFrameDataView view, int id, string path, FrameStats s)
    {
        string name = view.GetItemName(id);
        if (BenchOwned.Any(name.Contains))
        {
            s.gcBench += Gc(view, id);
            s.benchMs += Ms(view, id);
            return;
        }
        if (name == "GameObjectPool.Get") s.gcPoolGet += Gc(view, id);
        string here = path.Length == 0 ? name : path + "/" + name;
        double self = Gc(view, id);
        var children = new List<int>();
        view.GetItemChildren(id, children);
        foreach (int c in children)
        {
            self -= Gc(view, c);
            Walk(view, c, here, s);
        }
        if (!s.inGame || self <= 0) return;
        gcByPath.TryGetValue(here, out double total);
        gcByPath[here] = total + self;
    }

    static bool Contains(HierarchyFrameDataView view, int id, string marker)
    {
        if (view.GetItemName(id) == marker) return true;
        var children = new List<int>();
        view.GetItemChildren(id, children);
        foreach (int c in children)
            if (Contains(view, c, marker)) return true;
        return false;
    }

    static float Gc(HierarchyFrameDataView v, int id) => v.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnGcMemory);
    static float Ms(HierarchyFrameDataView v, int id) => v.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnTotalTime);

    static void Finish()
    {
        EditorApplication.update -= Tick;
        ProfilerDriver.enabled = false;
        string dir = OutDir(), label = Label();
        Directory.CreateDirectory(dir);

        var game = frames.Where(f => f.inGame).ToList();
        var lines = new List<string>
        {
            F("{0}: frames_lues={1} frames_jeu={2} frames_perdues={3}", label, frames.Count, game.Count, missedFrames),
            Stat(label, "gc_jeu_par_frame_B", game.Select(f => f.gcPlayerLoop - f.gcBench)),
            Stat(label, "gc_banc_par_frame_B", game.Select(f => f.gcBench)),
            Stat(label, "gc_pool_get_par_frame_B", game.Select(f => f.gcPoolGet)),
            Stat(label, "playerloop_hors_banc_ms", game.Select(f => f.playerLoopMs - f.benchMs)),
            Stat(label, "scripts_hors_banc_ms", game.Select(f => f.scriptsMs)),
            Stat(label, "physique_ms", game.Select(f => f.physicsMs)),
            F("{0}: frames_jeu_avec_gc={1}", label, game.Count(f => f.gcPlayerLoop - f.gcBench > 0)),
        };
        // A4 : frames de jeu hors ralenti et pendant le ralenti.
        foreach (bool bt in new[] { false, true })
        {
            var part = game.Where(f => f.bulletTime == bt).ToList();
            string tag = bt ? "ralenti" : "normal";
            lines.Add(Stat(label, tag + "_physique_ms", part.Select(f => f.physicsMs)));
            lines.Add(Stat(label, tag + "_pas_physiques_par_frame", part.Select(f => (float)f.physicsSteps)));
            lines.Add(Stat(label, tag + "_gc_jeu_par_frame_B", part.Select(f => f.gcPlayerLoop - f.gcBench)));
            lines.Add(Stat(label, tag + "_playerloop_hors_banc_ms", part.Select(f => f.playerLoopMs - f.benchMs)));
            lines.Add(F("{0}: {1}_frames_avec_gc={2}", label, tag, part.Count(f => f.gcPlayerLoop - f.gcBench > 0)));
        }

        var report = new StringBuilder();
        foreach (string line in lines)
        {
            report.AppendLine("# " + line);
            Debug.Log("[HotPathBench] " + line);
        }
        report.AppendLine("frame,in_game,bullet_time,playerloop_ms,scripts_ms,physics_ms,physics_steps,bench_ms,gc_playerloop_b,gc_bench_b,gc_pool_get_b");
        foreach (var f in frames)
            report.AppendLine(F("{0},{1},{2},{3:F4},{4:F4},{5:F4},{6},{7:F4},{8},{9},{10}", f.frame, f.inGame ? 1 : 0,
                f.bulletTime ? 1 : 0, f.playerLoopMs, f.scriptsMs, f.physicsMs, f.physicsSteps, f.benchMs,
                f.gcPlayerLoop, f.gcBench, f.gcPoolGet));
        File.WriteAllText(Path.Combine(dir, "hotpath-" + label + ".csv"), report.ToString());

        var byPath = new StringBuilder("gc_total_b,gc_par_frame_jeu_b,chemin\n");
        foreach (var kv in gcByPath.OrderByDescending(kv => kv.Value))
            byPath.AppendLine(F("{0},{1:F1},\"{2}\"", kv.Value, kv.Value / Math.Max(1, game.Count), kv.Key));
        File.WriteAllText(Path.Combine(dir, "hotpath-gc-par-chemin-" + label + ".csv"), byPath.ToString());

        Debug.Log("[HotPathBench] écrit dans " + dir);
        EditorApplication.Exit(game.Count > 0 ? 0 : 2);
    }

    static string Stat(string label, string name, IEnumerable<float> values)
    {
        var v = values.OrderBy(x => x).ToArray();
        if (v.Length == 0) return label + ": " + name + " n=0";
        return F("{0}: {1} n={2} moyenne={3:F3} mediane={4:F3} p95={5:F3} p99={6:F3} max={7:F3}", label, name, v.Length,
            v.Average(), v[v.Length / 2], v[(int)(v.Length * 0.95)], v[(int)(v.Length * 0.99)], v[v.Length - 1]);
    }

    static string F(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, format, args);
    static string OutDir() => SessionState.GetString(OutKey, "HotPathBenchResults");
    static string Label() => SessionState.GetString(LabelKey, "run");

    static void Fail(Exception e)
    {
        Debug.LogError("[HotPathBench] échec : " + e);
        EditorApplication.Exit(1);
    }

    static string Arg(string name, string fallback)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == name) return args[i + 1];
        return fallback;
    }
}
