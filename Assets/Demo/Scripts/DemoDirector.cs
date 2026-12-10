using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR;

// Démo sans casque (lot L5), dans la scène DemoTools (absente de l'APK) : un pilote scripté par
// fonctionnalité, qui rejoue chaque démo à l'identique pour les vidéos et captures du rendu.
//   Clavier (Play Mode ou build Linux) : 1 à 9 et F (Ghost Run, fantôme ; G est le grip du simulateur) lancent une démo, 0 les enchaîne, Échap arrête.
//   Hors démo, le XR Device Simulator (sample XRI) pilote le casque et les manettes à la souris.
//   Ligne de commande : -demo <id|all> [-demoOut <dossier>] [-demoFrames] ; quitte à la fin.
//     -demoOut  : temps figé à 30 i/s (Time.captureFramerate), rendu 1920×1080, un PNG par moment clé ;
//     -demoFrames : en plus, chaque image (frames/<id>/00000.png), à assembler avec ffmpeg.
//   Éditeur : FruitNinjaTools.DemoRunner.Run (batchmode) ouvre MainXRScene et lance le Play Mode.
[DefaultExecutionOrder(-1000)] // poses simulées écrites avant la lecture des TrackedPoseDriver
public class DemoDirector : MonoBehaviour
{
    public const int Width = 1920, Height = 1080, CaptureRate = 30;

    public static bool Finished { get; private set; }
    public static bool Failed { get; private set; }

    [SerializeField] GameObject deviceSimulator;

    static readonly DemoScenario[] Scenarios =
    {
        new SliceDemo(), new BombDemo(), new DissolveDemo(), new AvatarDemo(),
        new PoolDemo(), new ScoreDemo(), new VariantDemo(), new TorsoDemo(), new BulletTimeDemo(),
        new GhostRunDemo(),
    };

    public DemoRig Rig { get; private set; }
    public FruitSpawner Spawner { get; private set; }
    public string OutDir => outDir;   // null sans -demoOut

    readonly List<GameObject> spawned = new List<GameObject>();
    Camera demoCamera, captureCamera;
    Canvas overlay;
    Text caption, info, help;
    RenderTexture target;
    string outDir;
    bool everyFrame;
    int frameIndex;
    string pendingShot;
    DemoScenario current;
    Coroutine running;
    GameObject hiddenMenu;
    bool interactive, scenarioFailed;
    readonly List<Coroutine> children = new List<Coroutine>();

    IEnumerator Start()
    {
        Finished = Failed = false;
        while (!SceneBootstrap.ScenesReady || AssetLoader.Instance == null || !AssetLoader.Instance.IsReady) yield return null;
        yield return null; // variantes appliquées par AssetLoader
        Spawner = FindFirstObjectByType<FruitSpawner>();
        var args = Environment.GetCommandLineArgs();
        string requested = Arg(args, "-demo");
        // Casque réel branché (Play Mode avec Link...) : pas de simulateur ni de démo au clavier.
        interactive = !XRSettings.isDeviceActive;
        if (!interactive && requested == null) yield break;
        DemoRig.UseInputSystemTracking();
        BuildCameraAndOverlay();
        if (deviceSimulator != null) deviceSimulator.SetActive(interactive);
        if (requested == null) yield break;

        outDir = Arg(args, "-demoOut");
        everyFrame = args.Contains("-demoFrames");
        if (outDir != null)
        {
            Directory.CreateDirectory(outDir);
            Time.captureFramerate = CaptureRate;
            target = new RenderTexture(Width, Height, 24);
        }
        var list = requested == "all" ? Scenarios : Scenarios.Where(s => s.Id == requested).ToArray();
        if (list.Length == 0)
        {
            Debug.LogError($"[Demo] Démo inconnue : {requested} (ids : {string.Join(", ", Scenarios.Select(s => s.Id))}, all)");
            Failed = true;
        }
        else
        {
            running = StartCoroutine(RunAll(list));
            while (running != null) yield return null;
        }
        Finished = true;
        if (!Application.isEditor) Application.Quit(Failed ? 1 : 0);
    }

    void Update()
    {
        Rig?.Push();
        var keyboard = Keyboard.current;
        if (keyboard == null || !interactive || outDir != null) return;
        if (running != null)
        {
            if (keyboard.escapeKey.wasPressedThisFrame) Stop();
            return;
        }
        if (keyboard.digit0Key.wasPressedThisFrame)
        {
            running = StartCoroutine(RunAll(Scenarios));
            return;
        }
        for (int i = 0; i < Scenarios.Length; i++)
            if (keyboard[i < 9 ? Key.Digit1 + i : Key.F].wasPressedThisFrame)   // 10e démo : F, touche libre du simulateur
            {
                running = StartCoroutine(RunAll(new[] { Scenarios[i] }));
                return;
            }
    }

    void LateUpdate()
    {
        if (outDir == null || current == null || (pendingShot == null && !everyFrame)) return;
        captureCamera.Render();
        var previous = RenderTexture.active;
        RenderTexture.active = target;
        var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        RenderTexture.active = previous;
        byte[] png = image.EncodeToPNG();
        Destroy(image);
        if (pendingShot != null)
        {
            string path = Path.Combine(outDir, $"{Index(current) + 1:00}-{current.Id}-{pendingShot}.png");
            File.WriteAllBytes(path, png);
            Debug.Log($"[Demo] Capture {path} (t = {Time.time:0.000} s)");
            pendingShot = null;
        }
        if (everyFrame)
        {
            string dir = Path.Combine(outDir, "frames", current.Id);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, $"{frameIndex++:00000}.png"), png);
        }
    }

    IEnumerator RunAll(IReadOnlyList<DemoScenario> list)
    {
        if (deviceSimulator != null) deviceSimulator.SetActive(false); // il réécrirait les poses
        Rig = new DemoRig();
        foreach (var scenario in list)
        {
            current = scenario;
            frameIndex = 0;
            scenarioFailed = false;
            caption.text = $"{Index(scenario) + 1}/{Scenarios.Length} · {scenario.Title}  ({scenario.Origin})";
            info.text = "";
            help.enabled = false;
            Debug.Log($"[Demo] Début {scenario.Id} ({scenario.Duration:0} s)");
            float start = Time.time;
            var run = StartCoroutine(Guarded(scenario.Run(this)));
            while (!scenarioFailed && Time.time - start < scenario.Duration) yield return null;
            StopCoroutine(run);
            StopChildren();
            Debug.Log($"[Demo] Fin {scenario.Id} ({Time.time - start:0.0} s)" + (scenarioFailed ? " : ÉCHEC" : ""));
            Reset(scenario);
            current = null;
            yield return new WaitForSeconds(0.5f);
        }
        EndRun();
    }

    void Stop()
    {
        StopAllCoroutines();
        children.Clear();
        if (current != null) Reset(current);
        current = null;
        EndRun();
    }

    void EndRun()
    {
        Rig.Dispose();
        Rig = null;
        caption.text = info.text = "";
        help.enabled = outDir == null;
        if (deviceSimulator != null) deviceSimulator.SetActive(interactive && outDir == null);
        running = null;
    }

    // Exécute une coroutine et ses sous-coroutines (IEnumerator imbriqués) dans une seule coroutine
    // Unity : une exception, même dans un coup de sabre imbriqué, marque la démo en échec au lieu de
    // la bloquer, et l'arrêt de la démo arrête aussi les coups en cours.
    IEnumerator Guarded(IEnumerator root)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            bool more;
            try { more = stack.Peek().MoveNext(); }
            catch (Exception e)
            {
                Debug.LogError($"[Demo] {current?.Id} : {e}");
                Failed = scenarioFailed = true;
                yield break;
            }
            if (!more) stack.Pop();
            else if (stack.Peek().Current is IEnumerator nested) stack.Push(nested);
            else yield return stack.Peek().Current;
        }
    }

    // Coroutine lancée en parallèle de la démo (joueur automatique...), arrêtée à la fin de la démo.
    Coroutine StartChild(IEnumerator routine)
    {
        var child = StartCoroutine(Guarded(routine));
        children.Add(child);
        return child;
    }

    void StopChildren()
    {
        foreach (var child in children) StopCoroutine(child);
        children.Clear();
    }

    void Reset(DemoScenario scenario)
    {
        scenario.Cleanup(this);
        Time.timeScale = 1f;
        if (hiddenMenu != null) hiddenMenu.SetActive(true);
        hiddenMenu = null;
        if (PoolManager.Instance != null) PoolManager.Instance.ReturnAllActive();
        spawned.Clear();
        Rig.Guard();
        FirstPerson();
    }

    static int Index(DemoScenario scenario) => Array.IndexOf(Scenarios, scenario);

    // ---- Outils des scénarios ----

    public void Info(string text) => info.text = text;

    // Masque le menu de départ (panneau en espace monde devant le joueur) jusqu'à la fin de la démo.
    public void HideMenu()
    {
        hiddenMenu = FindFirstObjectByType<UIManager>().StartMenuPanel;
        if (hiddenMenu.activeSelf) hiddenMenu.SetActive(false);
        else hiddenMenu = null;
    }

    // Capture PNG de l'image en cours (seulement avec -demoOut).
    public void Shot(string name) => pendingShot = name;

    // Lance `routine` et prend les captures demandées (temps depuis le départ, en temps de jeu)
    // pendant `duration` secondes.
    // `everyFrame` (facultatif) est appelé à chaque image ; `routine` est arrêtée au bout de `duration`.
    public IEnumerator WithShots(IEnumerator routine, float duration, Action everyFrame, params (float at, string name)[] shots)
    {
        var started = routine != null ? StartChild(routine) : null;
        float start = Time.time;
        int next = 0;
        while (Time.time - start < duration)
        {
            everyFrame?.Invoke();
            if (next < shots.Length && Time.time - start >= shots[next].at) Shot(shots[next++].name);
            yield return null;
        }
        if (started != null)
        {
            StopCoroutine(started);
            children.Remove(started);
        }
    }

    // Vue à la 3e personne, fixe, en coordonnées du joueur.
    public void ThirdPerson(Vector3 bodyPosition, Vector3 bodyLookAt, float fieldOfView = 50f)
    {
        demoCamera.transform.position = Rig.World(bodyPosition);
        demoCamera.transform.LookAt(Rig.World(bodyLookAt));
        demoCamera.fieldOfView = fieldOfView;
        demoCamera.enabled = true;
        UseCamera(demoCamera);
    }

    // Vue du casque (caméra du rig) : flash de la bombe, UI de jeu.
    public void FirstPerson()
    {
        demoCamera.enabled = false;
        UseCamera(Camera.main);
    }

    // Prefab de fruit du spawner dont le nom contient `name` (Banana, Orange, RedApple...).
    public GameObject Fruit(string name) => Spawner.fruitPrefabs.First(p => p != null && p.name.Contains(name));
    public GameObject BombPrefab => Spawner.fruitPrefabs[Spawner.bombPrefabIndex];

    // Fruit ou bombe tiré du pool, immobile en `body` (sans gravité) ; rendu au pool en fin de démo.
    public GameObject Place(GameObject prefab, Vector3 body, float spin = 30f)
    {
        var go = PoolManager.Instance.Spawn(prefab, Rig.World(body), Quaternion.Euler(0f, 30f * spawned.Count, 0f));
        if (go == null) throw new InvalidOperationException("pool plein : " + prefab.name);
        if (!go.TryGetComponent(out Rigidbody body3d)) body3d = go.AddComponent<Rigidbody>();
        body3d.isKinematic = false;
        body3d.constraints = RigidbodyConstraints.None;
        body3d.useGravity = false;
        body3d.linearVelocity = Vector3.zero;
        body3d.angularVelocity = Vector3.up * spin * Mathf.Deg2Rad;
        spawned.Add(go);
        return go;
    }

    // Coup de sabre : le centre de la lame va de `from` à `to` (repère du joueur), lame orientée
    // selon `bladeDirection`, puis le sabre revient en garde. `duration` est en temps réel : depuis A4,
    // KatanaSlicer mesure la vitesse de la lame en temps réel, comme le bras du joueur sous ralenti.
    public IEnumerator Swing(bool left, Vector3 from, Vector3 to, Vector3 bladeDirection, float duration)
    {
        var rotation = Rig.BladeTowards(left, bladeDirection);
        for (float t = 0f; t < 0.25f; t += BulletTime.RealDeltaTime)
        {
            Rig.SetBlade(left, Vector3.Lerp(from - (to - from) * 0.3f, from, t / 0.25f), rotation);
            yield return null;
        }
        for (float t = 0f; t < duration; t += BulletTime.RealDeltaTime)
        {
            Rig.SetBlade(left, Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration)), rotation);
            yield return null;
        }
        Rig.SetBlade(left, to, rotation);
        yield return null;
        Rig.Guard();
    }

    // ---- Caméra, overlay ----

    void UseCamera(Camera camera)
    {
        if (captureCamera != null && captureCamera != camera && target != null) captureCamera.targetTexture = null;
        captureCamera = camera;
        if (target != null) camera.targetTexture = target;
        overlay.worldCamera = camera;
        overlay.planeDistance = camera.nearClipPlane + 0.02f;
    }

    void BuildCameraAndOverlay()
    {
        var main = Camera.main;
        demoCamera = new GameObject("Demo Camera").AddComponent<Camera>();
        demoCamera.CopyFrom(main);
        var urp = demoCamera.GetUniversalAdditionalCameraData();
        var mainUrp = main.GetUniversalAdditionalCameraData();
        urp.renderPostProcessing = mainUrp.renderPostProcessing;
        urp.antialiasing = mainUrp.antialiasing;
        demoCamera.stereoTargetEye = StereoTargetEyeMask.None;
        demoCamera.depth = main.depth + 10;
        demoCamera.nearClipPlane = 0.05f;
        demoCamera.enabled = false;

        overlay = new GameObject("Demo Overlay").AddComponent<Canvas>();
        overlay.renderMode = RenderMode.ScreenSpaceCamera;
        overlay.sortingOrder = 100;
        var scaler = overlay.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(Width, Height);
        caption = Label("Caption", TextAnchor.UpperLeft, 34, new Vector2(0f, 1f));
        info = Label("Info", TextAnchor.LowerLeft, 26, new Vector2(0f, 0f));
        var stamp = Label("Stamp", TextAnchor.UpperRight, 22, new Vector2(1f, 1f));
        stamp.text = (Application.isEditor ? "Éditeur Unity" : "Build Linux") + " · XR Device Simulator · sans casque";
        help = Label("Help", TextAnchor.LowerRight, 22, new Vector2(1f, 0f));
        help.text = "1-9, F : démos · 0 : toutes · Échap : arrêter\nSouris et clavier : XR Device Simulator";
        UseCamera(main);
    }

    Text Label(string name, TextAnchor anchor, int size, Vector2 pivot)
    {
        var text = new GameObject(name).AddComponent<Text>();
        text.transform.SetParent(overlay.transform, false);
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.alignment = anchor;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        var rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = pivot;
        rect.anchoredPosition = new Vector2(pivot.x < 0.5f ? 30f : -30f, pivot.y < 0.5f ? 24f : -24f);
        rect.sizeDelta = new Vector2(1200f, 300f);
        return text;
    }

    static string Arg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
