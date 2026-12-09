using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;

// Banc de coupe reproductible, sans casque (L2, mesure M3) :
//   Unity -batchmode -projectPath . -executeMethod SliceBench.Run -sliceBenchOut <dossier> -sliceBenchLabel <avant|apres>
// Scène vide, Slicer configuré comme dans la scène principale (dissolve, MaterialInstance),
// même fruit (Fruit_RedApple), mêmes plans de coupe, même graine. Une coupe par frame
// (SliceBenchDriver) ; le GC Alloc et le temps de chaque coupe sont relus dans le Profiler
// (marqueur « SliceBench.Cut »), puis la capture est enregistrée en .data.
public static class SliceBench
{
    const int WarmupCuts = 20;
    const int MeasuredCuts = 200;
    const string PendingKey = "SliceBench.Pending";
    const string OutKey = "SliceBench.Out";
    const string LabelKey = "SliceBench.Label";
    const string FruitPrefab = "Assets/Prefabs/Fruits/Fruit_RedApple.prefab";
    const string DissolveMaterialGuid = "1055ed5074944c428d8c77165996ca28";

    static SliceBenchDriver driver;

    public static void Run()
    {
        SessionState.SetBool(PendingKey, true);
        SessionState.SetString(OutKey, Arg("-sliceBenchOut", Path.GetFullPath("SliceBenchResults")));
        SessionState.SetString(LabelKey, Arg("-sliceBenchLabel", "run"));
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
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
        try { Setup(); }
        catch (Exception e) { Fail(e); }
    }

    static void Setup()
    {
        UnityEngine.Random.InitState(42);
        var slicer = new GameObject("Slicer").AddComponent<Slicer>();
        var so = new SerializedObject(slicer);
        so.FindProperty("dissolveMaterial").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(DissolveMaterialGuid));
        so.FindProperty("dissolveStrategy").enumValueIndex = 0;
        so.ApplyModifiedPropertiesWithoutUndo();

        var fruitPool = new GameObject("FruitPool").AddComponent<GameObjectPool>();
        fruitPool.Init(AssetDatabase.LoadAssetAtPath<GameObject>(FruitPrefab), 4);

        ProfilerDriver.ClearAllFrames();
        ProfilerDriver.profileEditor = false;
        ProfilerDriver.enabled = true;

        driver = new GameObject("SliceBenchDriver").AddComponent<SliceBenchDriver>();
        driver.slicer = slicer;
        driver.fruitPool = fruitPool;
        driver.warmupCuts = WarmupCuts;
        driver.totalCuts = WarmupCuts + MeasuredCuts;
        driver.stopwatchMs = new double[driver.totalCuts];
        driver.geometry = new string[driver.totalCuts];
        driver.Done = () => EditorApplication.delayCall += Finish;
    }

    static void Finish()
    {
        try
        {
            ProfilerDriver.enabled = false;
            var phases = new List<string>();
            var gc = new List<float>();
            var ms = new List<float>();
            var breakdown = new SortedDictionary<string, double>();
            int measuredFrames = 0;
            for (int f = ProfilerDriver.firstFrameIndex; f <= ProfilerDriver.lastFrameIndex && f >= 0; f++)
            {
                using (var view = ProfilerDriver.GetHierarchyFrameDataView(f, 0,
                           HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                           HierarchyFrameDataView.columnGcMemory, false))
                {
                    if (!view.valid) continue;
                    int id = FindItem(view, view.GetRootItemID(), out string phase);
                    if (id < 0) continue;
                    phases.Add(phase);
                    gc.Add(view.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnGcMemory));
                    ms.Add(view.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnTotalTime));
                    if (phase != "measured") continue;
                    measuredFrames++;
                    AddBreakdown(view, id, "", breakdown);
                }
            }

            string label = SessionState.GetString(LabelKey, "run");
            string dir = SessionState.GetString(OutKey, "SliceBenchResults");
            Directory.CreateDirectory(dir);
            ProfilerDriver.SaveProfile(Path.Combine(dir, "profiler-" + label + ".data"));

            var report = new StringBuilder();
            var lines = new List<string>
            {
                Summary(label, "warmup", phases, gc, ms),
                Summary(label, "measured", phases, gc, ms),
                StopwatchSummary(label, driver.stopwatchMs, WarmupCuts),
            };
            foreach (var kv in breakdown)
                if (kv.Value > 0)
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} gc_per_cut {1:F1} B : {2}",
                        label, kv.Value / Math.Max(1, measuredFrames), kv.Key));
            foreach (string line in lines)
            {
                report.AppendLine("# " + line);
                Debug.Log("[SliceBench] " + line);
            }
            report.AppendLine("frame,phase,gc_bytes,profiler_ms");
            for (int i = 0; i < gc.Count; i++)
                report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3:F4}", i, phases[i], gc[i], ms[i]));

            File.WriteAllLines(Path.Combine(dir, "geometry-" + label + ".txt"), driver.geometry);
            string path = Path.Combine(dir, "slicebench-" + label + ".csv");
            File.WriteAllText(path, report.ToString());
            Debug.Log("[SliceBench] coupes relues dans le Profiler : " + gc.Count + " ; écrit : " + path);
            EditorApplication.Exit(gc.Count == driver.totalCuts ? 0 : 2);
        }
        catch (Exception e) { Fail(e); }
    }

    static int FindItem(HierarchyFrameDataView view, int id, out string phase)
    {
        string name = view.GetItemName(id);
        phase = name == SliceBenchDriver.CutMarkerName ? "measured" : "warmup";
        if (name == SliceBenchDriver.CutMarkerName || name == SliceBenchDriver.WarmupMarkerName) return id;
        var children = new List<int>();
        view.GetItemChildren(id, children);
        foreach (int child in children)
        {
            int found = FindItem(view, child, out phase);
            if (found >= 0) return found;
        }
        return -1;
    }

    // GC propre de chaque échantillon sous la coupe (inclusif moins enfants), cumulé par chemin.
    static void AddBreakdown(HierarchyFrameDataView view, int id, string path, SortedDictionary<string, double> totals)
    {
        string here = path.Length == 0 ? view.GetItemName(id) : path + "/" + view.GetItemName(id);
        double self = view.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnGcMemory);
        var children = new List<int>();
        view.GetItemChildren(id, children);
        foreach (int child in children)
        {
            self -= view.GetItemColumnDataAsFloat(child, HierarchyFrameDataView.columnGcMemory);
            AddBreakdown(view, child, here, totals);
        }
        totals.TryGetValue(here, out double total);
        totals[here] = total + self;
    }

    static string StopwatchSummary(string label, double[] stopwatchMs, int from)
    {
        var t = new double[stopwatchMs.Length - from];
        Array.Copy(stopwatchMs, from, t, 0, t.Length);
        Array.Sort(t);
        return string.Format(CultureInfo.InvariantCulture, "{0} stopwatch measured: n={1} ms_median={2:F4} ms_p95={3:F4} ms_max={4:F4}",
            label, t.Length, t[t.Length / 2], t[(int)(t.Length * 0.95)], t[t.Length - 1]);
    }

    static string Summary(string label, string phase, List<string> phases, List<float> gc, List<float> ms)
    {
        var gl = new List<float>();
        var tl = new List<float>();
        for (int i = 0; i < phases.Count; i++)
            if (phases[i] == phase) { gl.Add(gc[i]); tl.Add(ms[i]); }
        if (gl.Count == 0) return label + " " + phase + ": n=0";
        var g = gl.ToArray();
        var t = tl.ToArray();
        Array.Sort(g);
        Array.Sort(t);
        double total = 0;
        foreach (float v in g) total += v;
        return string.Format(CultureInfo.InvariantCulture,
            "{0} {1}: n={2} gc_median={3} gc_max={4} gc_mean={5:F1} gc_total={6} ms_median={7:F4} ms_p95={8:F4} ms_max={9:F4}",
            label, phase, g.Length, g[g.Length / 2], g[g.Length - 1], total / g.Length, total,
            t[t.Length / 2], t[(int)(t.Length * 0.95)], t[t.Length - 1]);
    }

    static void Fail(Exception e)
    {
        Debug.LogError("[SliceBench] échec : " + e);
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
