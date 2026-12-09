#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;

// GC par image et par chemin d'appel, relu dans le Profiler de l'éditeur au fil des images (méthode
// du banc L3, HotPathBench). Une image compte pour la config X si elle contient le marqueur
// « tag + X ». Le GC des sous-arbres de la démo (owned) est retranché de celui du PlayerLoop.
// La lecture tourne dans EditorApplication.update, hors PlayerLoop : elle n'entre pas dans le GC relu.
public sealed class GcPathProbe : IDisposable
{
    public sealed class Config
    {
        public readonly List<double> game = new List<double>();    // PlayerLoop − démo (o/image)
        public readonly List<double> demo = new List<double>();
        public readonly List<double> watched = new List<double>(); // marqueurs « watchPrefix* »
        public readonly Dictionary<string, double> selfByPath = new Dictionary<string, double>();
    }

    readonly string tag, watchPrefix;
    readonly string[] owned;
    int next = -1;

    public readonly Dictionary<string, Config> Configs = new Dictionary<string, Config>();
    public int Missed { get; private set; }

    public GcPathProbe(string tag, string watchPrefix, params string[] owned)
    {
        this.tag = tag;
        this.watchPrefix = watchPrefix;
        this.owned = owned;
        ProfilerDriver.ClearAllFrames();
        ProfilerDriver.profileEditor = false;
        ProfilerDriver.enabled = true;
        EditorApplication.update += Read;
    }

    public void Dispose()
    {
        Read();
        EditorApplication.update -= Read;
        ProfilerDriver.enabled = false;
    }

    void Read()
    {
        int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
        if (last < 0) return;
        if (next < 0) next = first;
        if (next < first) { Missed += first - next; next = first; }
        for (; next <= last; next++)
        {
            using var view = ProfilerDriver.GetHierarchyFrameDataView(next, 0,
                HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnGcMemory, false);
            if (view.valid) Analyse(view);
        }
    }

    void Analyse(HierarchyFrameDataView view)
    {
        var top = new List<int>();
        view.GetItemChildren(view.GetRootItemID(), top);
        int playerLoop = top.Find(id => view.GetItemName(id) == "PlayerLoop");
        if (playerLoop == 0) return;
        string id = FindTag(view, playerLoop);
        if (id == null) return;
        if (!Configs.TryGetValue(id, out var config)) Configs[id] = config = new Config();

        double demo = 0, watched = 0;
        Walk(view, playerLoop, "", config, ref demo, ref watched);
        config.game.Add(Gc(view, playerLoop) - demo);
        config.demo.Add(demo);
        config.watched.Add(watched);
    }

    // GC propre (inclusif moins enfants) par chemin, hors sous-arbres de la démo.
    void Walk(HierarchyFrameDataView view, int id, string path, Config config, ref double demo, ref double watched)
    {
        string name = view.GetItemName(id);
        foreach (var o in owned)
            if (name.Contains(o)) { demo += Gc(view, id); return; }
        if (name.StartsWith(watchPrefix)) watched += Gc(view, id);
        string here = path.Length == 0 ? name : path + "/" + name;
        double self = Gc(view, id);
        var children = new List<int>();
        view.GetItemChildren(id, children);
        foreach (int c in children)
        {
            self -= Gc(view, c);
            Walk(view, c, here, config, ref demo, ref watched);
        }
        if (self <= 0) return;
        config.selfByPath.TryGetValue(here, out double total);
        config.selfByPath[here] = total + self;
    }

    string FindTag(HierarchyFrameDataView view, int id)
    {
        string name = view.GetItemName(id);
        if (name.StartsWith(tag)) return name.Substring(tag.Length);
        var children = new List<int>();
        view.GetItemChildren(id, children);
        foreach (int c in children)
        {
            string found = FindTag(view, c);
            if (found != null) return found;
        }
        return null;
    }

    static double Gc(HierarchyFrameDataView view, int id) => view.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnGcMemory);
}
#endif
