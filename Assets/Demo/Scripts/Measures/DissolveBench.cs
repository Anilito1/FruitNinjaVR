using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEngine;

// Banc du bonus A1 (dissolution en coroutine), lancé par FruitNinjaTools.DissolveMeasure dans une
// scène vide. Pour chaque stratégie de matériau : `count` morceaux actifs,
//   repos       : morceaux actifs qui ne se dissolvent pas (120 images) ;
//   dissolution : cycles de dissolution enchaînés (120 images) ;
// coût par image (médiane) des marqueurs Profiler BehaviourUpdate (Update des MonoBehaviour) et
// CoroutinesDelayedCalls (reprise des coroutines « yield return null »), puis contrôles de Finished :
// un seul par dissolution, aucun après annulation (ResetForReuse, désactivation).
public class DissolveBench : MonoBehaviour
{
    public static bool Done { get; private set; }
    public static bool Failed { get; private set; }

    public Material material;
    public string outPath;
    public int count = 512;

    const int Frames = 120;

    readonly List<DissolvablePiece> pieces = new List<DissolvablePiece>();
    int finished;

    IEnumerator Start()
    {
        Done = Failed = false;
        Time.captureFramerate = 30; // temps de jeu fixe : une dissolution (0,4 s) = 12 images
        bool usesUpdate = typeof(DissolvablePiece).GetMethod("Update", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null;
        var report = new StringBuilder();
        report.AppendLine($"DissolvablePiece : {(usesUpdate ? "Update()" : "coroutine")} · {count} morceaux · Unity {Application.unityVersion} · {SystemInfo.processorType}");
        report.AppendLine("stratégie\tphase\tUpdate DissolvablePiece appelés/image\tBehaviourUpdate (ms, médiane)\tCoroutinesDelayedCalls (ms, médiane)\ttotal scripts (ms)");
        foreach (DissolvablePiece.Strategy strategy in System.Enum.GetValues(typeof(DissolvablePiece.Strategy)))
        {
            Create(strategy);
            for (int i = 0; i < 30; i++) yield return null;

            var idle = new Sampler();
            for (int i = 0; i < Frames; i++) { yield return null; idle.Sample(); }
            report.AppendLine(idle.Line(strategy, "repos", usesUpdate ? count : 0));

            var active = new Sampler();
            finished = 0;
            int cycles = 0;
            StartAll();
            bool restarted = false;
            for (int i = 0; i < Frames; i++)
            {
                yield return null;
                // L'image de la relance (512 ResetForReuse + StartDissolve dans ce banc) n'est pas comptée.
                if (!restarted) active.Sample();
                restarted = finished == count * (cycles + 1);
                if (restarted) { cycles++; StartAll(); }
            }
            report.AppendLine(active.Line(strategy, "dissolution", usesUpdate ? count : 0) + $"\t({cycles} cycles complets)");

            yield return Checks(strategy, report);
            foreach (var piece in pieces) Destroy(piece.gameObject);
            pieces.Clear();
            yield return null;
        }
        File.WriteAllText(outPath, report.ToString());
        Debug.Log("[DissolveBench]\n" + report);
        Done = true;
    }

    IEnumerator Checks(DissolvablePiece.Strategy strategy, StringBuilder report)
    {
        finished = 0;
        StartAll();
        for (int i = 0; i < 3; i++) yield return null;
        foreach (var piece in pieces) piece.StartDissolve(); // relance en cours de dissolution
        for (int i = 0; i < 40; i++) yield return null;
        int restarted = finished;

        finished = 0;
        StartAll();
        for (int i = 0; i < 3; i++) yield return null;
        foreach (var piece in pieces) piece.ResetForReuse(material, material, material.GetColor(DissolvablePiece.EdgeColorId)); // retour au pool
        for (int i = 0; i < 40; i++) yield return null;
        int afterReset = finished;

        finished = 0;
        StartAll();
        for (int i = 0; i < 3; i++) yield return null;
        foreach (var piece in pieces) piece.gameObject.SetActive(false);
        foreach (var piece in pieces) piece.gameObject.SetActive(true);
        for (int i = 0; i < 40; i++) yield return null;
        int afterDisable = finished;

        if (restarted != count || afterReset != 0 || afterDisable != 0) Failed = true;
        report.AppendLine($"{strategy}\tcontrôles Finished\trelance en cours : {restarted}/{count} attendu {count} · " +
                          $"ResetForReuse en cours : {afterReset} attendu 0 · désactivation en cours : {afterDisable} attendu 0");
    }

    void Create(DissolvablePiece.Strategy strategy)
    {
        for (int i = 0; i < count; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.position = new Vector3(i % 32, i / 32, 20f) * 0.3f;
            var piece = go.AddComponent<DissolvablePiece>();
            piece.Initialize(material, strategy);
            piece.ResetForReuse(material, material, material.GetColor(DissolvablePiece.EdgeColorId));
            piece.Finished += _ => finished++;
            pieces.Add(piece);
        }
    }

    void StartAll()
    {
        foreach (var piece in pieces)
        {
            piece.ResetForReuse(material, material, material.GetColor(DissolvablePiece.EdgeColorId));
            piece.StartDissolve();
        }
    }

    sealed class Sampler
    {
        readonly ProfilerRecorder update = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "BehaviourUpdate");
        readonly ProfilerRecorder coroutines = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "CoroutinesDelayedCalls");
        readonly List<double> updateMs = new List<double>(), coroutineMs = new List<double>();

        public void Sample()
        {
            if (!update.Valid || !coroutines.Valid) throw new System.InvalidOperationException("marqueur Profiler introuvable");
            updateMs.Add(update.LastValue / 1e6);
            coroutineMs.Add(coroutines.LastValue / 1e6);
        }

        public string Line(DissolvablePiece.Strategy strategy, string phase, int updates)
        {
            update.Dispose();
            coroutines.Dispose();
            double u = Median(updateMs), c = Median(coroutineMs);
            return $"{strategy}\t{phase}\t{updates}\t{u:0.000}\t{c:0.000}\t{u + c:0.000}";
        }

        static double Median(List<double> values)
        {
            var sorted = values.Skip(1).OrderBy(v => v).ToList(); // 1re valeur : image précédant la phase
            return sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
        }
    }
}
