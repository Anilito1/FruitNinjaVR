#if UNITY_EDITOR
using System;
using System.Diagnostics;
using Unity.Profiling;
using UnityEngine;

// Pilote runtime du banc de coupe (Editor/SliceBench) : une coupe par frame dans la
// PlayerLoop, encadrée par le marqueur Profiler « SliceBench.Cut ». Le GC Alloc et le temps
// par coupe sont relus dans les données du Profiler par le script éditeur.
public class SliceBenchDriver : MonoBehaviour
{
    public const string WarmupMarkerName = "SliceBench.WarmupCut";
    public const string CutMarkerName = "SliceBench.Cut";
    static readonly ProfilerMarker WarmupMarker = new ProfilerMarker(WarmupMarkerName);
    static readonly ProfilerMarker CutMarker = new ProfilerMarker(CutMarkerName);

    public Slicer slicer;
    public GameObjectPool fruitPool;
    public int warmupCuts;
    public int totalCuts;
    public double[] stopwatchMs;
    public string[] geometry;
    public Action Done;

    int cut = -1;

    void Update()
    {
        if (cut < 0) { cut = 0; return; } // première frame : laisse le Start du Slicer passer
        if (cut >= totalCuts) return;

        var fruit = fruitPool.Get(new Vector3(0f, 1.2f, 0.6f), Quaternion.Euler(0f, cut * 23f, 0f));
        float a = cut * 37f * Mathf.Deg2Rad;
        Vector3 n = new Vector3(Mathf.Cos(a), 0.35f, Mathf.Sin(a)).normalized;
        Vector3 p = fruit.transform.position;

        ProfilerMarker marker = cut < warmupCuts ? WarmupMarker : CutMarker;
        long t0 = Stopwatch.GetTimestamp();
        marker.Begin();
        slicer.SliceObject(fruit, n, p, out GameObject pieceA, out GameObject pieceB);
        marker.End();
        stopwatchMs[cut] = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;

        geometry[cut] = Signature(pieceA) + ";" + Signature(pieceB);
        Release(pieceA);
        Release(pieceB);
        if (++cut == totalCuts) Done?.Invoke();
    }

    // Signature géométrique d'un morceau (hors fenêtre mesurée) : sommets, index par
    // sous-mesh, bounds et sommes des positions, normales et UV, pour comparer avant/après.
    static string Signature(GameObject piece)
    {
        if (piece == null) return "null";
        Mesh m = piece.GetComponent<MeshFilter>().sharedMesh;
        Vector3 sp = Vector3.zero, sn = Vector3.zero;
        Vector2 su = Vector2.zero;
        foreach (var v in m.vertices) sp += v;
        foreach (var v in m.normals) sn += v;
        foreach (var v in m.uv) su += v;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0} v={1} i0={2} i1={3} c={4:F4},{5:F4},{6:F4} s={7:F4},{8:F4},{9:F4} sp={10:F3},{11:F3},{12:F3} sn={13:F2},{14:F2},{15:F2} su={16:F3},{17:F3}",
            piece.name, m.vertexCount, m.GetIndexCount(0), m.GetIndexCount(1),
            m.bounds.center.x, m.bounds.center.y, m.bounds.center.z, m.bounds.size.x, m.bounds.size.y, m.bounds.size.z,
            sp.x, sp.y, sp.z, sn.x, sn.y, sn.z, su.x, su.y);
    }

    static void Release(GameObject piece)
    {
        if (piece == null) return;
        if (piece.TryGetComponent(out PooledObject po)) po.ReturnToPool();
        else Destroy(piece);
    }
}
#endif
