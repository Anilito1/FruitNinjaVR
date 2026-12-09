using System.Collections;
using UnityEngine;

// Score et coroutines (Part 5) : vraie partie en vue casque, jouée par DemoBot. Le minuteur de
// partie et les lancers sont des coroutines (GameManager, FruitSpawner) ; fin de partie à 18 s.
public class ScoreDemo : DemoScenario
{
    public override string Id => "score";
    public override string Title => "Score, combos et minuteur (coroutines)";
    public override string Origin => "Part 5";
    public override float Duration => 24f;

    public override IEnumerator Run(DemoDirector demo)
    {
        demo.FirstPerson();
        var game = GameManager.Instance;
        game.SetDifficulty(DifficultySettings.Difficulty.Easy);
        game.StartGame();
        yield return demo.WithShots(DemoBot.Play(demo), 18f, () => demo.Info(
                $"Score {game.GetCurrentScore()} · fruits coupés {game.GetTotalFruitsSliced()} · vies {game.GetCurrentLives()} · " +
                $"temps restant {game.GetTimeRemaining():0} s\nMinuteur et lancers : coroutines (GameManager, FruitSpawner)."),
            (5f, "partie"), (14f, "score"));
        demo.Rig.Guard();
        if (game.IsGameRunning()) game.EndGame();
        demo.Info($"Fin de partie : score {game.GetCurrentScore()}, {game.GetTotalFruitsSliced()} fruits coupés.");
        yield return new WaitForSeconds(2f);
        demo.Shot("fin");
    }

    public override void Cleanup(DemoDirector demo) => GameManager.Instance.GoToMenu();
}
