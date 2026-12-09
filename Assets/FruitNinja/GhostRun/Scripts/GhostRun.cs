using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;

// Ghost Run (bonus A3) : chaque manche du joueur est enregistrée dans un journal (GhostRunClip) :
// poses de la tête et des mains à 50 Hz, apparitions, coupes et bombes horodatées. La meilleure
// manche est rejouée par un rival sur la même vague (graine du spawner fixée au départ) : ses coupes
// sont des événements, le fruit n° k n'est coupé que s'il est encore là, et son score est séparé.
// Composant désactivé par défaut : le jeu reste celui de la Part 5 ; la démo « ghost-run » l'active.
public class GhostRun : MonoBehaviour
{
    static readonly int GripLeftId = Animator.StringToHash("GripL");
    static readonly int GripRightId = Animator.StringToHash("GripR");
    static readonly ProfilerMarker RecordMarker = new ProfilerMarker("GhostRun.Record");   // enregistrement
    static readonly ProfilerMarker ReplayMarker = new ProfilerMarker("GhostRun.Replay");   // coupes du rival

    [Header("Joueur")]
    [SerializeField] Transform head;              // Main Camera
    [SerializeField] Transform leftController;
    [SerializeField] Transform rightController;
    [SerializeField] Transform floor;             // XR Origin
    [SerializeField] Animator playerAnimator;     // PlayerAvatar : fermeture des mains
    [SerializeField] GhostRunRival rival;

    [Header("Manche")]
    [Tooltip("Graine du spawner quand aucun journal n'est rejoué.")]
    [SerializeField] int seed = 12345;
    [SerializeField] float sampleRate = 50f;
    [Tooltip("Garde la meilleure manche dans persistentDataPath/ghostrun-best.json et la recharge au lancement.")]
    [SerializeField] bool persistBest = true;
    [Tooltip("Rejoue les coupes du rival (désactivé : le rival ne fait que ses gestes).")]
    [SerializeField] bool replayCuts = true;

    FruitSpawner spawner;
    Slicer slicer;
    bool running;
    float roundStart;
    GhostRunClip recording;
    GhostRunClip replay;
    float nextSample;
    int bombsSeen;
    Vector3 frameOrigin;
    Quaternion frameRotation;

    // Apparitions de la manche en cours : le n° k identifie le même fruit à l'enregistrement et au rejeu.
    readonly List<GameObject> spawned = new List<GameObject>(512);
    readonly Dictionary<GameObject, int> serial = new Dictionary<GameObject, int>(256);
    readonly Dictionary<GameObject, string> names = new Dictionary<GameObject, string>(128);
    readonly List<int> replaySpawns = new List<int>(512);   // indices des événements Spawn du journal rejoué
    int eventCursor;

    int rivalScore, rivalConsecutive;
    float rivalLastFruit;

    public GhostRunClip Best { get; set; }
    public GhostRunClip LastRecorded { get; private set; }
    public bool PersistBest { get => persistBest; set => persistBest = value; }
    public bool ReplayCuts { get => replayCuts; set => replayCuts = value; }
    public bool IsRunning => running;
    public int RivalScore => rivalScore;
    public int RivalCuts { get; private set; }
    public Vector3 LastRivalCut { get; private set; }  // point de la dernière coupe du rival (monde)
    public int RivalMissedCuts { get; private set; }   // fruit déjà coupé par le joueur, ou plus là
    public int SpawnsChecked { get; private set; }
    public int SpawnsMatched { get; private set; }     // même objet, même position que dans le journal

    static string BestPath => Path.Combine(Application.persistentDataPath, "ghostrun-best.json");

    void Awake()
    {
        if (!persistBest || !File.Exists(BestPath)) return;
        var clip = ScriptableObject.CreateInstance<GhostRunClip>();
        JsonUtility.FromJsonOverwrite(File.ReadAllText(BestPath), clip);
        if (clip.frames.Count > 0) Best = clip;
    }

    void OnEnable() => KatanaSlicer.FruitSliced += OnPlayerSlice;

    void OnDisable()
    {
        KatanaSlicer.FruitSliced -= OnPlayerSlice;
        if (running) EndRound();
    }

    void Update()
    {
        var game = GameManager.Instance;
        if (game == null) return;
        bool gameRunning = game.IsGameRunning();
        if (gameRunning && !running) BeginRound();
        else if (!gameRunning && running) EndRound();
        if (!running) return;
        using var _ = ReplayMarker.Auto();
        ReplayEvents(Time.time - roundStart);
    }

    // Après Update : les poses du casque et des manettes de cette image sont à jour.
    void LateUpdate()
    {
        if (!running) return;
        using var _ = RecordMarker.Auto();
        float t = Time.time - roundStart;
        if (t >= nextSample)
        {
            recording.frames.Add(new GestureFrame
            {
                time = t,
                head = ToRun(head),
                left = ToRun(leftController),
                right = ToRun(rightController),
                gripLeft = playerAnimator != null ? playerAnimator.GetFloat(GripLeftId) : 0f,
                gripRight = playerAnimator != null ? playerAnimator.GetFloat(GripRightId) : 0f,
            });
            nextSample += 1f / sampleRate;
            if (nextSample <= t) nextSample = t + 1f / sampleRate;   // image longue : pas de rattrapage en rafale
        }

        int bombs = GameManager.Instance.GetTotalBombsTouched();
        for (; bombsSeen < bombs; bombsSeen++)
            recording.events.Add(new GhostRunEvent { time = t, type = GhostRunEventType.Bomb, index = -1 });
    }

    // La partie vient de démarrer : graine fixée avant le premier tirage du spawner (2 s de délai).
    void BeginRound()
    {
        if (spawner == null) spawner = FindFirstObjectByType<FruitSpawner>();
        if (slicer == null) slicer = FindFirstObjectByType<Slicer>();
        replay = Best;
        spawner.SetSeed(replay != null ? replay.seed : seed);
        PoolManager.Instance.Spawned += OnSpawned;

        running = true;
        roundStart = Time.time;
        spawned.Clear();
        serial.Clear();
        SpawnsChecked = SpawnsMatched = 0;
        bombsSeen = GameManager.Instance.GetTotalBombsTouched();

        recording = ScriptableObject.CreateInstance<GhostRunClip>();
        int capacity = Mathf.CeilToInt((GameManager.Instance.gameDuration + 5f) * sampleRate);
        recording.frames = new List<GestureFrame>(capacity);
        recording.events = new List<GhostRunEvent>(1024);
        recording.seed = replay != null ? replay.seed : seed;
        recording.sampleRate = sampleRate;
        frameOrigin = head.position;
        frameOrigin.y = floor.position.y;
        frameRotation = Quaternion.Euler(0f, AvatarBodyDriver.HeadYaw(head), 0f);
        recording.eyeHeight = head.position.y - floor.position.y;
        nextSample = 0f;

        rivalScore = rivalConsecutive = 0;
        rivalLastFruit = float.NegativeInfinity;
        RivalCuts = RivalMissedCuts = 0;
        eventCursor = 0;
        replaySpawns.Clear();
        if (replay == null) return;
        for (int i = 0; i < replay.events.Count; i++)
            if (replay.events[i].type == GhostRunEventType.Spawn) replaySpawns.Add(i);
        if (rival != null) rival.Play(replay, head, floor, playerAnimator != null ? playerAnimator.transform : null,
                                      leftController, rightController);
    }

    void EndRound()
    {
        running = false;
        if (PoolManager.Instance != null) PoolManager.Instance.Spawned -= OnSpawned;
        if (rival != null) rival.Stop();

        recording.score = GameManager.Instance != null ? GameManager.Instance.GetCurrentScore() : 0;
        LastRecorded = recording;
        Debug.Log($"[GhostRun] Manche : {recording.frames.Count} poses sur {recording.Duration:0.0} s " +
                  $"({recording.frames.Count / Mathf.Max(recording.Duration, 0.01f):0.0} Hz), " +
                  $"{recording.Count(GhostRunEventType.Spawn)} apparitions, {recording.Count(GhostRunEventType.Slice)} coupes, " +
                  $"{recording.Count(GhostRunEventType.Bomb)} bombes, score {recording.score}" +
                  (replay != null ? $" ; rival : score {rivalScore}, {RivalCuts} coupes rejouées, {RivalMissedCuts} sans fruit, " +
                                    $"apparitions identiques {SpawnsMatched}/{SpawnsChecked}" : ""));

        // Manche sans pose (composant coupé dès le départ) : rien à rejouer.
        if (recording.frames.Count == 0 || (Best != null && recording.score <= Best.score)) return;
        Best = recording;
        if (persistBest) File.WriteAllText(BestPath, JsonUtility.ToJson(recording));
    }

    // Fruits et bombes : le spawner leur ajoute FruitController ou BombController après cet appel.
    void OnSpawned(GameObject go)
    {
        int k = spawned.Count;
        spawned.Add(go);
        serial[go] = k;
        if (!names.TryGetValue(go, out string objectName)) names[go] = objectName = go.name;
        Vector3 position = go.transform.position;
        recording.events.Add(new GhostRunEvent
        {
            time = Time.time - roundStart, type = GhostRunEventType.Spawn, index = k, name = objectName, position = position,
        });

        if (replay == null || k >= replaySpawns.Count) return;
        var expected = replay.events[replaySpawns[k]];
        SpawnsChecked++;
        if (expected.name == objectName && (expected.position - position).sqrMagnitude < 1e-4f) SpawnsMatched++;
    }

    void OnPlayerSlice(GameObject fruit, Vector3 point, Vector3 normal)
    {
        if (!running) return;
        var controller = fruit.GetComponentInParent<FruitController>();
        if (controller == null || !serial.TryGetValue(controller.gameObject, out int k)) return;
        recording.events.Add(new GhostRunEvent
        {
            time = Time.time - roundStart, type = GhostRunEventType.Slice, index = k,
            position = point - controller.transform.position, normal = normal,
        });
    }

    // Événements du journal rejoué arrivés à échéance : coupes et bombes du rival.
    void ReplayEvents(float t)
    {
        if (replay == null) return;
        var events = replay.events;
        for (; eventCursor < events.Count && events[eventCursor].time <= t; eventCursor++)
        {
            var e = events[eventCursor];
            if (e.type == GhostRunEventType.Slice && replayCuts) RivalSlice(e);
            else if (e.type == GhostRunEventType.Bomb) RivalBomb();
        }
    }

    // Coupe du rival : le fruit n° k de cette manche, s'il est encore actif et pas encore coupé.
    void RivalSlice(GhostRunEvent e)
    {
        if (e.index >= spawned.Count) { RivalMissedCuts++; return; }
        GameObject go = spawned[e.index];
        if (!go.activeInHierarchy || serial[go] != e.index || !go.TryGetComponent(out FruitController fruit) || !fruit.TryMarkSliced())
        {
            RivalMissedCuts++;
            return;
        }

        Vector3 point = go.transform.position + e.position;
        slicer.Slice(go, point, e.normal, null, rival != null ? rival.EdgeColor : (Color?)null);
        if (GameFX.Instance != null) GameFX.Instance.PlayFruitJuice(point, fruit.juiceColor);
        if (AudioManager.Instance != null) AudioManager.Instance.PlayFruitSlice();
        RivalCuts++;
        LastRivalCut = point;

        // Mêmes règles que GameManager.OnFruitSliced : combo, puis points du fruit.
        var game = GameManager.Instance;
        if (Time.time - rivalLastFruit <= game.comboTimeWindow)
        {
            if (++rivalConsecutive >= game.fruitsForCombo)
            {
                rivalScore += game.pointsPerCombo;
                rivalConsecutive = 0;
            }
        }
        else rivalConsecutive = 1;
        rivalLastFruit = Time.time;
        rivalScore += fruit.isSpecial ? fruit.pointsValue : game.pointsPerFruit;
        if (rival != null) rival.ShowScore(rivalScore);
    }

    void RivalBomb()
    {
        rivalScore = Mathf.Max(0, rivalScore - GameManager.Instance.bombPenalty);
        rivalConsecutive = 0;
        if (rival != null) rival.ShowScore(rivalScore);
    }

    GesturePose ToRun(Transform t)
    {
        Quaternion inverse = Quaternion.Inverse(frameRotation);
        return new GesturePose { position = inverse * (t.position - frameOrigin), rotation = inverse * t.rotation };
    }
}
