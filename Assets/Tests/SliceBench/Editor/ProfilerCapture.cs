using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

// Capture PNG de la fenêtre Profiler sur une capture du banc de coupe (éditeur graphique,
// lancé sous Xvfb pour ne rien afficher sur le bureau) :
//   xvfb-run -s "-screen 0 1920x1080x24" Unity -projectPath . -executeMethod ProfilerCapture.Run
//     -captureData <profiler.data> -capturePng <sortie.png>
//     [-captureView hierarchy]
// Ouvre la capture, sélectionne la frame dont la coupe mesurée a le GC Alloc médian (vue
// Timeline, ou Hierarchy filtrée sur « SliceBench ») et lit les pixels de la fenêtre.
public static class ProfilerCapture
{
    const string Marker = "SliceBench.Cut";
    static string pngPath;
    static int frame;
    static int waitFrames;
    static ProfilerWindow window;

    public static void Run()
    {
        try
        {
            string data = Arg("-captureData");
            pngPath = Arg("-capturePng");
            if (!ProfilerDriver.LoadProfile(data, false)) throw new IOException("lecture impossible : " + data);
            frame = MedianFrame();

            window = EditorWindow.GetWindow<ProfilerWindow>();
            window.position = new Rect(0, 0, 1880, 1020);
            window.Show();
            window.selectedFrameIndex = frame;
            waitFrames = 120;
            EditorApplication.update += Tick;
        }
        catch (Exception e) { Debug.LogError("[ProfilerCapture] " + e); EditorApplication.Exit(1); }
    }

    static void Tick()
    {
        try
        {
            window.Repaint();
            // La vue se choisit une fois l'interface du module construite (sinon NullReference).
            if (waitFrames == 60 && Arg("-captureView") == "hierarchy") ShowHierarchy();
            if (--waitFrames > 0) return;
            EditorApplication.update -= Tick;

            Rect r = window.position;
            Color[] pixels = InternalEditorUtility.ReadScreenPixel(new Vector2(r.x, r.y), (int)r.width, (int)r.height);
            var tex = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGB24, false);
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(pngPath, tex.EncodeToPNG());
            Debug.Log("[ProfilerCapture] frame " + frame + " -> " + pngPath);
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogError("[ProfilerCapture] " + e); EditorApplication.Exit(1); }
    }

    // Vue Hierarchy du module CPU (propriété interne ViewType), filtrée sur le marqueur du banc.
    static void ShowHierarchy()
    {
        var cpu = window.GetFrameTimeViewSampleSelectionController(ProfilerWindow.cpuModuleIdentifier);
        var viewType = cpu.GetType().GetProperty("ViewType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        viewType.SetValue(cpu, Enum.ToObject(viewType.PropertyType, 0));
        cpu.sampleNameSearchFilter = "SliceBench";
    }

    static int MedianFrame()
    {
        var frames = new System.Collections.Generic.List<(float gc, int f)>();
        for (int f = ProfilerDriver.firstFrameIndex; f <= ProfilerDriver.lastFrameIndex && f >= 0; f++)
        {
            using (var view = ProfilerDriver.GetHierarchyFrameDataView(f, 0,
                       HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnGcMemory, false))
            {
                if (!view.valid) continue;
                int id = Find(view, view.GetRootItemID());
                if (id >= 0) frames.Add((view.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnGcMemory), f));
            }
        }
        frames.Sort((a, b) => a.gc.CompareTo(b.gc));
        return frames.Count > 0 ? frames[frames.Count / 2].f : ProfilerDriver.lastFrameIndex;
    }

    static int Find(HierarchyFrameDataView view, int id)
    {
        if (view.GetItemName(id) == Marker) return id;
        var children = new System.Collections.Generic.List<int>();
        view.GetItemChildren(id, children);
        foreach (int c in children)
        {
            int found = Find(view, c);
            if (found >= 0) return found;
        }
        return -1;
    }

    static string Arg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == name) return args[i + 1];
        return null;
    }
}
