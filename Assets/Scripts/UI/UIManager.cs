using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;

public class UIManager : MonoBehaviour
{
    public static UIManager Instance { get; private set; }

    [Header("ROOT PANELS")]
    public GameObject StartMenuPanel;
    public GameObject DifficultyPanel;
    public GameObject GameUIPanel;
    public GameObject GameOverPanel;

    [Header("StartMenuPanel children")]
    public TextMeshProUGUI TitleText;
    public Button StartButton;
    public Button QuitButton;
    public TextMeshProUGUI HighScoreText;

    [Header("DifficultyPanel children")]
    public TextMeshProUGUI DifficultyTitleText;
    public Button EasyButton;
    public Button NormalButton;
    public Button HardButton;
    public Button ExtremeButton;
    public Button BackButton;
    public TextMeshProUGUI EasyDescriptionText;
    public TextMeshProUGUI NormalDescriptionText;
    public TextMeshProUGUI HardDescriptionText;
    public TextMeshProUGUI ExtremeDescriptionText;

    [Header("GameUIPanel children")]
    public TextMeshProUGUI ScoreText;
    public TextMeshProUGUI TimerText;
    public TextMeshProUGUI LivesText;
    public TextMeshProUGUI ComboText;
    public TextMeshProUGUI DifficultyIndicatorText;

    [Header("GameOverPanel children")]
    public TextMeshProUGUI GameOverTitle;
    public TextMeshProUGUI FinalScoreText;
    public TextMeshProUGUI BestScoreText;
    public TextMeshProUGUI FruitsSlicedText;
    public TextMeshProUGUI BombsTouchedText;
    public Button RestartButton;
    public Button MenuButton;

    // internes
    [SerializeField, Range(0.1f, 0.2f)] float scoreRefreshInterval = 0.15f;
    private int shownScore;
    private Coroutine scoreRefresh;
    private int highScore;
    private Coroutine timeWarningCo;
    private GameManager gm;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    public void InitializeUI(GameManager gameManager)
    {
        gm = gameManager;

        highScore = PlayerPrefs.GetInt("HighScore", 0);
        if (HighScoreText) HighScoreText.text = $"Best: {highScore}";

        StopScoreRefresh();
        SetOnlyActive(StartMenuPanel);

        // Boutons Start Menu
        if (StartButton)
        {
            StartButton.onClick.RemoveAllListeners();
            StartButton.onClick.AddListener(() => ShowDifficultyPanel());
        }
        if (QuitButton)
        {
            QuitButton.onClick.RemoveAllListeners();
            QuitButton.onClick.AddListener(() => gm.QuitGame());
        }

        // Boutons Difficulté
        if (EasyButton)
        {
            EasyButton.onClick.RemoveAllListeners();
            EasyButton.onClick.AddListener(() => SelectDifficulty(DifficultySettings.Difficulty.Easy));
        }
        if (NormalButton)
        {
            NormalButton.onClick.RemoveAllListeners();
            NormalButton.onClick.AddListener(() => SelectDifficulty(DifficultySettings.Difficulty.Normal));
        }
        if (HardButton)
        {
            HardButton.onClick.RemoveAllListeners();
            HardButton.onClick.AddListener(() => SelectDifficulty(DifficultySettings.Difficulty.Hard));
        }
        if (ExtremeButton)
        {
            ExtremeButton.onClick.RemoveAllListeners();
            ExtremeButton.onClick.AddListener(() => SelectDifficulty(DifficultySettings.Difficulty.Extreme));
        }
        if (BackButton)
        {
            BackButton.onClick.RemoveAllListeners();
            BackButton.onClick.AddListener(() => ShowStartMenu());
        }

        // Boutons Game Over
        if (RestartButton)
        {
            RestartButton.onClick.RemoveAllListeners();
            RestartButton.onClick.AddListener(() => gm.RestartGame());
        }
        if (MenuButton)
        {
            MenuButton.onClick.RemoveAllListeners();
            MenuButton.onClick.AddListener(() => gm.GoToMenu());
        }

        // Descriptions des difficultés
        UpdateDifficultyDescriptions();

        // Valeurs par défaut
        UpdateScore(0);
        UpdateTime(gm.gameDuration);
        UpdateLives(gm.startLives);
        UpdateCombo(0);
    }

    private void UpdateDifficultyDescriptions()
    {
        if (EasyDescriptionText)
            EasyDescriptionText.text = "5 vies • Spawn lent • Peu de bombes";
        
        if (NormalDescriptionText)
            NormalDescriptionText.text = "3 vies • Spawn normal • Bombes modérées";
        
        if (HardDescriptionText)
            HardDescriptionText.text = "2 vies • Spawn rapide • Plus de bombes";
        
        if (ExtremeDescriptionText)
            ExtremeDescriptionText.text = "1 vie • Spawn très rapide • Beaucoup de bombes";
    }

    // ==================== SCREENS ====================
    private void SetOnlyActive(GameObject panelToShow)
    {
        GameObject[] all = { StartMenuPanel, DifficultyPanel, GameUIPanel, GameOverPanel };
        foreach (var go in all)
            if (go) go.SetActive(go == panelToShow);
    }

    public void ShowDifficultyPanel()
    {
        SetOnlyActive(DifficultyPanel);
        if (DifficultyTitleText) DifficultyTitleText.text = "Choisissez la difficulté";
    }

    private void SelectDifficulty(DifficultySettings.Difficulty difficulty)
    {
        gm.SetDifficulty(difficulty);
        gm.StartGame();
    }

    public void ShowGameUI(int score, float timeRemaining, int lives)
    {
        SetOnlyActive(GameUIPanel);
        StopScoreRefresh();
        shownScore = score;
        UpdateScore(score);
        scoreRefresh = StartCoroutine(RefreshScore());
        UpdateTime(timeRemaining);
        UpdateLives(lives);
        UpdateCombo(0);
        ShowTimeWarning(false);
        
        // Afficher la difficulté actuelle
        if (DifficultyIndicatorText)
            DifficultyIndicatorText.text = $"Difficulté: {gm.difficultySettings.GetDifficultyName()}";
    }

    public void ShowGameOverPanel(int finalScore, int fruits, int bombs)
    {
        StopScoreRefresh();
        ShowTimeWarning(false);
        if (finalScore > highScore)
        {
            highScore = finalScore;
            PlayerPrefs.SetInt("HighScore", highScore);
            PlayerPrefs.Save();
        }

        SetOnlyActive(GameOverPanel);

        if (GameOverTitle)    GameOverTitle.text = "Game Over";
        if (FinalScoreText)   FinalScoreText.text = $"Score: {finalScore}";
        if (BestScoreText)    BestScoreText.text = $"Best: {highScore}";
        if (FruitsSlicedText) FruitsSlicedText.text = $"Fruits Sliced: {fruits}";
        if (BombsTouchedText) BombsTouchedText.text = $"Bombs Touched: {bombs}";

        if (HighScoreText) HighScoreText.text = $"Best: {highScore}";
    }

    public void ShowStartMenu()
    {
        StopScoreRefresh();
        ShowTimeWarning(false);
        SetOnlyActive(StartMenuPanel);
        if (HighScoreText) HighScoreText.text = $"Best: {highScore}";
    }

    // ==================== UPDATES ====================
    IEnumerator RefreshScore()
    {
        // Temps réel (A4) : le score doit rester rafraîchi toutes les 0,1 à 0,2 s pour le joueur (E5).
        // Avec WaitForSeconds, le bullet-time à ×0,35 espacerait les rafraîchissements de 0,43 s.
        // En pause, le score ne change pas : le rafraîchissement ne fait rien.
        var wait = new WaitForSecondsRealtime(scoreRefreshInterval);
        while (gm.IsGameRunning())
        {
            yield return wait;
            int current = gm.GetCurrentScore();
            if (current == shownScore) continue;
            shownScore = current;
            UpdateScore(current);
        }
        scoreRefresh = null;
    }

    void StopScoreRefresh()
    {
        if (scoreRefresh == null) return;
        StopCoroutine(scoreRefresh);
        scoreRefresh = null;
    }

    public void UpdateScore(int score)
    {
        // SetText avec format numérique : pas de chaîne allouée à chaque changement de score (en build).
        if (ScoreText) ScoreText.SetText("Score: {0}", score);
    }

    public void UpdateTime(float timeRemaining)
    {
        if (TimerText)
        {
            int m = Mathf.FloorToInt(timeRemaining / 60f);
            int s = Mathf.FloorToInt(timeRemaining % 60f);
            TimerText.text = $"{m:00}:{s:00}";
        }
    }

    public void UpdateLives(int lives)
    {
        if (LivesText) LivesText.text = $"Lives: {lives}";
    }

    public void UpdateCombo(int combo)
    {
        if (ComboText)
        {
            // Appelé à chaque coupe : SetText n'alloue pas, contrairement à la chaîne interpolée (≈ 60 o).
            if (combo > 0) ComboText.SetText("Combo: x{0}", combo);
            else ComboText.text = "";
        }
    }

    // B3 : appelé une seule fois au passage sous 10 s (GameManager). Avant, il était appelé
    // à chaque frame et relançait le clignotement avant sa première bascule : il ne se voyait pas.
    public void ShowTimeWarning(bool on)
    {
        if (!TimerText) return;

        if (!on)
        {
            if (timeWarningCo != null) StopCoroutine(timeWarningCo);
            timeWarningCo = null;
            TimerText.color = Color.white;
            return;
        }

        if (timeWarningCo == null) timeWarningCo = StartCoroutine(AnimateTimeWarning());
    }

    // ==================== COROUTINES ====================
    // Temps réel (A4) : comme le score, l'alerte du minuteur est lue par le joueur ; elle clignote au même
    // rythme pendant le bullet-time. Une attente par lancement : arrêtée en pleine attente, une instance
    // partagée garderait son échéance et raccourcirait le 1er clignotement de la partie suivante.
    private IEnumerator AnimateTimeWarning()
    {
        var blinkWait = new WaitForSecondsRealtime(0.3f);
        while (true)
        {
            TimerText.color = Color.red;   yield return blinkWait;
            TimerText.color = Color.white; yield return blinkWait;
        }
    }
}