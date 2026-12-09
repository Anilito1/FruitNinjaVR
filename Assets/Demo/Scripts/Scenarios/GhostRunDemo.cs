using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using Object = UnityEngine.Object;

// Ghost Run (bonus A3) : une manche de référence jouée par le bot est enregistrée (poses à 50 Hz,
// apparitions, coupes, bombes), puis rejouée par le rival violet pendant un duel contre un joueur plus
// lent, sur la même vague. Avec -ghostMeasure, la même manche est ensuite rejouée sans joueur dans trois
// configurations (sans rival, rival sans coupes, rival complet) pour mesurer le coût du rival (fiche E4).
public class GhostRunDemo : DemoScenario
{
    public override string Id => "ghost-run";
    public override string Title => "Ghost Run : la meilleure manche rejouée par un rival";
    public override string Origin => "idée phare, Part 4 facultatif";
    public override float Duration => Measure ? 130f : 52f;

    const float Round = 20f;               // durée d'une manche dans la démo (s)
    const float StepHz = 72f;              // temps fixe des captures : fréquence du Quest
    static readonly Vector3 View = new Vector3(-0.45f, 2.15f, -1.7f);   // derrière le joueur : textes lisibles
    static readonly Vector3 LookAt = new Vector3(0.5f, 1.15f, 1.2f);
    static bool Measure => Environment.GetCommandLineArgs().Contains("-ghostMeasure");
    // GC par chemin d'appel (éditeur) : allume le Profiler, ce qui fausse les temps et le compteur
    // « GC Allocated In Frame » de la même passe. À lancer dans une passe à part.
    static bool GcPaths => Environment.GetCommandLineArgs().Contains("-ghostGcPaths");
    static readonly ProfilerMarker DuelTag = new ProfilerMarker("GhostRunMeasure.duel");

    float savedDuration;
    int savedCaptureFramerate;
    Action<GameObject, Vector3, Vector3> onPlayerCut;
    readonly List<(string name, ProfilerRecorder recorder)> recorders = new List<(string, ProfilerRecorder)>();
    Camera measureCamera;
#if UNITY_EDITOR
    GcPathProbe probe;
#endif

    public override IEnumerator Run(DemoDirector demo)
    {
        var game = GameManager.Instance;
        savedDuration = game.gameDuration;
        savedCaptureFramerate = Time.captureFramerate;
        var run = Object.FindFirstObjectByType<GhostRun>(FindObjectsInactive.Include);
        if (run == null) throw new InvalidOperationException("GhostRun absent de la scène (outil GhostRunSetup)");
        game.gameDuration = Round;
        game.SetDifficulty(DifficultySettings.Difficulty.Easy);
        if (Time.captureFramerate > 0) Time.captureFramerate = (int)StepHz;   // 72 Hz : poses à 50 Hz
        run.PersistBest = false;
        run.ReplayCuts = true;
        run.Best = null;
        run.enabled = true;
        demo.HideMenu();
        demo.ThirdPerson(View, LookAt, 60f);

        demo.Info("Manche de référence : le bot joue avec le vrai sabre. Ghost Run enregistre les poses (50 Hz), " +
                  "les apparitions, les coupes et les bombes.");
        game.StartGame();
        yield return demo.WithShots(DemoBot.Play(demo), Round + 0.3f, null, (9f, "enregistrement"));
        while (run.IsRunning) yield return null;
        var journal = run.LastRecorded;
        demo.Rig.Guard();
        demo.Info($"Journal : {journal.frames.Count} poses ({journal.frames.Count / journal.Duration:0} Hz), " +
                  $"{journal.Count(GhostRunEventType.Spawn)} apparitions, {journal.Count(GhostRunEventType.Slice)} coupes, " +
                  $"{journal.Count(GhostRunEventType.Bomb)} bombe(s). Score {journal.score}.");
        yield return new WaitForSeconds(2f);
        demo.Shot("journal");
        yield return new WaitForSeconds(1f);

#if UNITY_EDITOR
        if (GcPaths) probe = new GcPathProbe("GhostRunMeasure.", "GhostRun.", "Demo", "MeasureCost");
#endif
        run.Best = journal;
        game.StartGame();
        bool rivalShot = false, playerShot = false;
        int cuts = 0;
        Vector3 playerCut = Vector3.zero;
        int playerCuts = 0;
        onPlayerCut = (_, point, __) => { playerCut = point; playerCuts++; };
        KatanaSlicer.FruitSliced += onPlayerCut;
        float start = Time.time;
        float closeUpUntil = 0f, shotAt = 0f;
        string pendingShot = null;
        int seenPlayerCuts = 0;
        yield return demo.WithShots(DemoBot.Play(demo, 0.8f), Round + 0.3f, () =>
        {
            float t = Time.time - start;
            DuelTag.Begin();
            DuelTag.End();
            demo.Info($"Duel sur la même vague : toi {game.GetCurrentScore()} · rival {run.RivalScore}\n" +
                      "Les coupes du rival sont des événements du journal : liseré violet. Celles du joueur : liseré orange.");
            // Gros plan 0,15 s après la coupe : la dissolution (0,4 s) montre alors son liseré.
            if (pendingShot != null && Time.time >= shotAt)
            {
                demo.Shot(pendingShot);
                pendingShot = null;
                closeUpUntil = Time.time + 0.6f;
            }
            if (closeUpUntil > 0f && Time.time > closeUpUntil)
            {
                demo.ThirdPerson(View, LookAt, 60f);
                closeUpUntil = 0f;
            }
            if (pendingShot == null && closeUpUntil == 0f && t > 4f && !rivalShot && run.RivalCuts > cuts)
            {
                CloseUp(demo, run.LastRivalCut);
                pendingShot = "lisere-rival";
                shotAt = Time.time + 0.15f;
                rivalShot = true;
            }
            else if (pendingShot == null && closeUpUntil == 0f && t > 6f && rivalShot && !playerShot && playerCuts > seenPlayerCuts)
            {
                CloseUp(demo, playerCut);
                pendingShot = "lisere-joueur";
                shotAt = Time.time + 0.15f;
                playerShot = true;
            }
            cuts = run.RivalCuts;
            seenPlayerCuts = playerCuts;
        }, (3f, "duel-1"), (11f, "duel-2"));
        KatanaSlicer.FruitSliced -= onPlayerCut;
        onPlayerCut = null;
        while (run.IsRunning) yield return null;
        demo.Rig.Guard();
        demo.ThirdPerson(View, LookAt, 60f);
        demo.Info($"Fin du duel : toi {game.GetCurrentScore()}, rival {run.RivalScore} " +
                  $"({run.RivalCuts} coupes rejouées, {run.RivalMissedCuts} fruits déjà coupés ou partis). " +
                  $"Vague identique : {run.SpawnsMatched}/{run.SpawnsChecked} apparitions.");
        Debug.Log($"[GhostRunDemo] Duel : joueur {game.GetCurrentScore()} ({playerCuts} coupes), rival {run.RivalScore}, coupes du rival " +
                  $"{run.RivalCuts} réussies / {run.RivalMissedCuts} sans fruit, apparitions identiques {run.SpawnsMatched}/{run.SpawnsChecked}");
        yield return new WaitForSeconds(1f);
        demo.Shot("duel-fin");
        yield return new WaitForSeconds(1.5f);

        if (demo.OutDir != null)
            File.WriteAllText(Path.Combine(demo.OutDir, "ghost-run-journal.json"), JsonUtility.ToJson(journal));
        if (Measure) yield return MeasureCost(demo, run, journal);
        ReleaseMeasure();
    }

    public override void Cleanup(DemoDirector demo)
    {
        if (onPlayerCut != null) KatanaSlicer.FruitSliced -= onPlayerCut;
        onPlayerCut = null;
        ReleaseMeasure();
        var run = Object.FindFirstObjectByType<GhostRun>(FindObjectsInactive.Include);
        if (run != null) run.enabled = false;
        var game = GameManager.Instance;
        game.gameDuration = savedDuration;
        game.GoToMenu();
        Time.captureFramerate = savedCaptureFramerate;
    }

    // Gros plan de côté sur un point de coupe (monde), pour voir la couleur du liseré pendant la dissolution.
    static void CloseUp(DemoDirector demo, Vector3 world)
    {
        var target = demo.Rig.Body(world);
        demo.ThirdPerson(target + new Vector3(-0.6f, 0.1f, 0.1f), target, 40f);
    }

    // ---- Mesure du coût du rival (fiche E4) ----

    static readonly (ProfilerCategory category, string name)[] Counters =
    {
        (ProfilerCategory.Render, "Draw Calls Count"), (ProfilerCategory.Render, "Batches Count"),
        (ProfilerCategory.Render, "SetPass Calls Count"), (ProfilerCategory.Render, "Triangles Count"),
        (ProfilerCategory.Memory, "GC Allocated In Frame"), (ProfilerCategory.Internal, "Main Thread"),
        (ProfilerCategory.Scripts, "GhostRun.Rival"), (ProfilerCategory.Scripts, "GhostRun.Replay"),
        (ProfilerCategory.Scripts, "GhostRun.Record"),
    };

    IEnumerator MeasureCost(DemoDirector demo, GhostRun run, GhostRunClip journal)
    {
        var game = GameManager.Instance;
        var camera = measureCamera = new GameObject("GhostRunMeasureCamera").AddComponent<Camera>();
        camera.CopyFrom(Camera.main);
        camera.enabled = false;
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.targetTexture = new RenderTexture(1280, 720, 24);
        camera.fieldOfView = 60f;
        camera.transform.position = demo.Rig.World(View);
        camera.transform.LookAt(demo.Rig.World(LookAt));

        foreach (var (category, name) in Counters)
            recorders.Add((name, ProfilerRecorder.StartNew(category, name)));
        // Animation : marqueurs de temps dont le nom contient « Anim » (Animator, évaluation du rig,
        // DirectorUpdateAnimation…), tous threads ; seuls ceux qui ont mesuré quelque chose sont écrits.
        var handles = new List<ProfilerRecorderHandle>();
        ProfilerRecorderHandle.GetAvailable(handles);
        foreach (var handle in handles)
        {
            var description = ProfilerRecorderHandle.GetDescription(handle);
            if (description.Name.Contains("Anim") && description.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds)
                recorders.Add((description.Name, new ProfilerRecorder(handle, 1,
                    ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately)));
        }

        var configs = new (string id, GhostRunClip clip, bool cuts, string label)[]
        {
            ("sans-rival", null, false, "rival invisible (pas de lecture)"),
            ("rival-gestes", journal, false, "rival visible, gestes seuls"),
            ("rival-complet", journal, true, "rival visible, gestes et coupes"),
        };
        var table = new StringBuilder("config\tmetric\tunit\tframes\tmedian\tmean\tp95\tmax\n");
        foreach (var config in configs)
        {
            demo.Info($"Mesure du coût du rival : {config.label}. Même manche, sans joueur, 72 Hz.");
            run.Best = config.clip;
            run.ReplayCuts = config.cuts;
            game.StartGame();
            var samples = recorders.Select(_ => new List<double>((int)(Round * StepHz) + 64)).ToArray();
            var tag = new ProfilerMarker("GhostRunMeasure." + config.id);   // image mesurée, pour GcPathProbe
            float start = Time.time;
            while (game.IsGameRunning())
            {
                camera.Render();
                yield return null;
                if (Time.time - start < 1f) continue;   // départ : préchauffage
                tag.Begin();
                tag.End();
                for (int i = 0; i < recorders.Count; i++) samples[i].Add(recorders[i].recorder.LastValue);
            }
            while (run.IsRunning) yield return null;
            for (int i = 0; i < recorders.Count; i++)
                if (recorders[i].recorder.Valid && samples[i].Any(v => v != 0))
                    table.Append(Row(config.id, recorders[i].name, recorders[i].recorder.UnitType, samples[i]));
            Debug.Log($"[GhostRunDemo] Mesure {config.id} : {samples[0].Count} images, rival {run.RivalScore} " +
                      $"({run.RivalCuts} coupes), apparitions identiques {run.SpawnsMatched}/{run.SpawnsChecked}");
            yield return new WaitForSeconds(1.5f);
        }
        string dir = demo.OutDir ?? Application.persistentDataPath;
#if UNITY_EDITOR
        if (probe != null) WriteGcPaths(table, dir);
#endif
        string file = Path.Combine(dir, "ghost-run-mesure.tsv");
        File.WriteAllText(file, table.ToString());
        Debug.Log($"[GhostRunDemo] Mesure écrite : {file}");
    }

    // Fin de mesure, ou arrêt de la démo (Échap) en cours de mesure.
    void ReleaseMeasure()
    {
        foreach (var (_, recorder) in recorders) recorder.Dispose();
        recorders.Clear();
        if (measureCamera != null)
        {
            Object.Destroy(measureCamera.targetTexture);
            Object.Destroy(measureCamera.gameObject);
            measureCamera = null;
        }
#if UNITY_EDITOR
        probe?.Dispose();
        probe = null;
#endif
    }

#if UNITY_EDITOR
    // GC par image (jeu hors démo, démo, marqueurs GhostRun.*) et 15 premiers chemins par config.
    void WriteGcPaths(StringBuilder table, string dir)
    {
        var gcProbe = probe;
        probe = null;
        gcProbe.Dispose();   // relit les dernières images
        var paths = new StringBuilder("config\tpath\tframes\tself_gc_total_o\tself_gc_per_frame_o\n");
        foreach (var (id, gc) in gcProbe.Configs)
        {
            table.Append(Row(id, "GC jeu (PlayerLoop - démo)", ProfilerMarkerDataUnit.Bytes, gc.game));
            table.Append(Row(id, "GC démo", ProfilerMarkerDataUnit.Bytes, gc.demo));
            table.Append(Row(id, "GC GhostRun.*", ProfilerMarkerDataUnit.Bytes, gc.watched));
            foreach (var (path, total) in gc.selfByPath.OrderByDescending(p => p.Value).Take(15))
                paths.Append($"{id}\t{path}\t{gc.game.Count}\t{total:0}\t" +
                             $"{(total / gc.game.Count).ToString("0.#", CultureInfo.InvariantCulture)}\n");
        }
        File.WriteAllText(Path.Combine(dir, "ghost-run-gc-chemins.tsv"), paths.ToString());
        Debug.Log($"[GhostRunDemo] GC par chemin : {gcProbe.Configs.Count} configs, {gcProbe.Missed} images perdues par le Profiler");
    }
#endif

    static string Row(string config, string metric, ProfilerMarkerDataUnit unit, List<double> values)
    {
        bool time = unit == ProfilerMarkerDataUnit.TimeNanoseconds;
        double scale = time ? 1e-6 : 1.0;   // ns → ms
        var sorted = values.Select(v => v * scale).OrderBy(v => v).ToArray();
        string F(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        return $"{config}\t{metric}\t{(time ? "ms" : unit == ProfilerMarkerDataUnit.Bytes ? "o" : "n")}\t{sorted.Length}\t" +
               $"{F(sorted[sorted.Length / 2])}\t{F(sorted.Average())}\t{F(sorted[(int)(sorted.Length * 0.95)])}\t{F(sorted[^1])}\n";
    }
}
