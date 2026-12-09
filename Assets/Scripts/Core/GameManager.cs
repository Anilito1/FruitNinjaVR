using UnityEngine;
using System.Collections;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Game Settings")]
    public int pointsPerFruit = 10;
    public int pointsPerCombo = 50;
    public int bombPenalty = 25;
    public float gameDuration = 120f;

    [Header("Combo System")]
    public float comboTimeWindow = 2.0f;
    public int fruitsForCombo = 3;

    [Header("Difficulty Settings")]
    public DifficultySettings difficultySettings = new DifficultySettings();

    // État
    public int startLives { get; private set; } = 3; // Sera mis à jour selon la difficulté
    private int currentScore = 0;
    private int currentLives;
    private float gameTimeRemaining;
    private bool gameRunning = false;
    private int consecutiveFruits = 0;
    private float lastFruitTime = 0f;
    private int totalFruitsSliced = 0;
    private int totalBombsTouched = 0;

    private Coroutine gameTimerCoroutine;
    private BulletTime bulletTime;

    // Références
    private FruitSpawner fruitSpawner;
    private UIManager ui;

    private void Awake()
    {
        if (Instance != null)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (!TryGetComponent(out bulletTime)) bulletTime = gameObject.AddComponent<BulletTime>();
    }

    // L'UI est dans InteractionScene, chargée en additif par SceneBootstrap.
    private IEnumerator Start()
    {
        while (!SceneBootstrap.ScenesReady) yield return null;

        fruitSpawner = FindFirstObjectByType<FruitSpawner>();
        ui = FindFirstObjectByType<UIManager>();

        if (ui == null) Debug.LogError("UIManager non trouvé dans la scène.");
        if (fruitSpawner == null) Debug.LogError("FruitSpawner non trouvé dans la scène.");

        ui?.InitializeUI(this);
    }

    // ==================== DIFFICULTÉ ====================
    public void SetDifficulty(DifficultySettings.Difficulty difficulty)
    {
        difficultySettings.currentDifficulty = difficulty;
        startLives = difficultySettings.GetLives();
        
        // Appliquer les paramètres au spawner
        if (fruitSpawner != null)
        {
            fruitSpawner.minSpawnInterval = difficultySettings.GetMinSpawnInterval();
            fruitSpawner.maxSpawnInterval = difficultySettings.GetMaxSpawnInterval();
            fruitSpawner.bombSpawnChance = difficultySettings.GetBombChance();
        }
    }

    // ==================== CYCLE DE JEU ====================
    public void StartGame()
    {
        if (gameRunning) return;

        currentScore = 0;
        currentLives = startLives;
        gameTimeRemaining = gameDuration;
        gameRunning = true;

        consecutiveFruits = 0;
        lastFruitTime = float.NegativeInfinity;
        totalFruitsSliced = 0;
        totalBombsTouched = 0;

        fruitSpawner?.StartSpawnSystem();

        if (gameTimerCoroutine != null) StopCoroutine(gameTimerCoroutine);
        gameTimerCoroutine = StartCoroutine(GameTimerCoroutine());

        ui?.ShowGameUI(currentScore, gameTimeRemaining, currentLives);
    }

    public void EndGame()
    {
        if (!gameRunning) return;
        gameRunning = false;

        if (gameTimerCoroutine != null) { StopCoroutine(gameTimerCoroutine); gameTimerCoroutine = null; }
        fruitSpawner?.StopSpawning();
        CleanupObjects();
        ResetTime();

        ui?.ShowGameOverPanel(currentScore, totalFruitsSliced, totalBombsTouched);
    }

    public void RestartGame()
    {
        StopRunningGame();
        ui?.ShowDifficultyPanel(); // Retour à la sélection de difficulté
    }

    public void GoToMenu()
    {
        StopRunningGame();
        ui?.ShowStartMenu();
    }

    private void StopRunningGame()
    {
        gameRunning = false;
        if (gameTimerCoroutine != null) { StopCoroutine(gameTimerCoroutine); gameTimerCoroutine = null; }
        fruitSpawner?.StopSpawning();
        CleanupObjects();
        ResetTime();
    }

    // Ne touche timeScale que si la pause ou le ralenti l'ont changé.
    private void ResetTime()
    {
        if (bulletTime.Paused) bulletTime.SetPaused(false);
        if (bulletTime.Active) bulletTime.Stop();
    }

    // Pause (timeScale 0) : le ralenti en cours est figé, puis reprend où il en était.
    public void SetPaused(bool paused)
    {
        if (paused && !gameRunning) return;
        bulletTime.SetPaused(paused);
    }

    public bool IsPaused() => bulletTime.Paused;
    public BulletTime BulletTime => bulletTime;

    public void QuitGame()
    {
        if (gameRunning) EndGame();
        StartCoroutine(QuitAfterRelease());
    }

    // On quitte le contexte : le contenu Addressables est libéré dans l'ordre
    // (instances poolées, puis handles, puis Resources.UnloadUnusedAssets) avant de quitter.
    private IEnumerator QuitAfterRelease()
    {
        if (AssetLoader.Instance != null) yield return AssetLoader.Instance.ReleaseAll();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ==================== SCORE / FRUITS ====================
    public void OnFruitSliced(GameObject fruit)
    {
        if (!gameRunning) return;

        totalFruitsSliced++;

        float t = Time.time;
        if (t - lastFruitTime <= comboTimeWindow)
        {
            consecutiveFruits++;
            if (consecutiveFruits >= fruitsForCombo) AwardCombo();
        }
        else
        {
            consecutiveFruits = 1;
        }
        lastFruitTime = t;

        // Fruit bonus (Part 1) : ses points remplacent ceux d'un fruit normal. Le Slicer a déjà
        // rendu le fruit coupé au pool (inactif) : sans includeInactive, le bonus n'était jamais reconnu.
        FruitController fc = fruit != null ? fruit.GetComponentInParent<FruitController>(true) : null;
        bool isBonus = fc != null && fc.isSpecial;
        AddScore(isBonus ? fc.pointsValue : pointsPerFruit);
        if (isBonus)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.PlayScoreBonus();
            bulletTime.Trigger(); // A4
        }
        ui?.UpdateCombo(consecutiveFruits);
    }

    public void OnBombTouched()
    {
        if (!gameRunning) return;

        totalBombsTouched++;
        AddScore(-bombPenalty);
        LoseLife();
        consecutiveFruits = 0;
        ui?.UpdateCombo(0);
    }

    public void OnFruitMissed(GameObject fruit)
    {
        if (!gameRunning) return;
        consecutiveFruits = 0;
        ui?.UpdateCombo(0);
    }

    private void AwardCombo()
    {
        AddScore(pointsPerCombo);
        consecutiveFruits = 0;
        ui?.UpdateCombo(0);
    }

    // B3 : le temps est décompté à chaque frame (fin de partie exacte), mais le texte TMP
    // n'est réécrit que quand la seconde affichée change, et l'alerte n'est lancée qu'une fois.
    private IEnumerator GameTimerCoroutine()
    {
        int shownSecond = Mathf.FloorToInt(gameTimeRemaining);
        bool warningShown = false;
        while (gameRunning && gameTimeRemaining > 0f)
        {
            // Temps de jeu : la pause fige le minuteur, et le bullet-time le ralentit avec le
            // reste du monde (le joueur gagne un peu de temps réel, ce qui fait partie du bonus).
            gameTimeRemaining -= Time.deltaTime;

            float shown = Mathf.Max(0f, gameTimeRemaining);
            int second = Mathf.FloorToInt(shown);
            if (second != shownSecond)
            {
                shownSecond = second;
                ui?.UpdateTime(shown);
            }
            if (!warningShown && gameTimeRemaining <= 10f)
            {
                warningShown = true;
                ui?.ShowTimeWarning(true);
            }
            if (gameTimeRemaining <= 0f) break;

            yield return null;
        }
        EndGame();
    }

    private void CleanupObjects()
    {
        PoolManager.Instance?.ReturnAllActive();

        // Morceaux de fruits découpés (Task 2)
        var pieces = FindObjectsByType<SlicedPiece>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (var p in pieces) if (p != null) Retire(p.gameObject);
    }

    static void Retire(GameObject go)
    {
        var po = go.GetComponent<PooledObject>();
        if (po != null) po.ReturnToPool();
        else Destroy(go);
    }

    public void AddScore(int points)
    {
        currentScore = Mathf.Max(0, currentScore + points);
    }

    private void LoseLife()
    {
        currentLives--;
        ui?.UpdateLives(currentLives);

        if (currentLives <= 0) EndGame();
    }

    // Getters
    public bool IsGameRunning() => gameRunning;
    public int GetCurrentScore() => currentScore;
    public int GetCurrentLives() => currentLives;
    public float GetTimeRemaining() => gameTimeRemaining;
    public int GetTotalFruitsSliced() => totalFruitsSliced;
    public int GetTotalBombsTouched() => totalBombsTouched;
}