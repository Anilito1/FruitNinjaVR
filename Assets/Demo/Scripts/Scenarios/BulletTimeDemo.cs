using System.Collections;
using UnityEngine;

// Bullet-time (A4) : vraie partie en vue casque. Le fruit bonus (variante de la pomme rouge, tirée
// du pool) est coupé : le monde passe à ×0,35 pendant 3 s réelles, puis revient en 0,6 s. Le sabre
// reste en temps réel. Au milieu du ralenti, une pause d'1 s le fige, puis il reprend où il en était.
// Les attentes de la démo comptent en temps réel (BulletTime.RealDeltaTime), comme le ralenti.
public class BulletTimeDemo : DemoScenario
{
    public override string Id => "bullet-time";
    public override string Title => "Bullet-time : fruit bonus, ralenti et pause";
    public override string Origin => "Part 5 (A4)";
    public override float Duration => 12f;

    static readonly Vector3 Target = new Vector3(0f, 1.3f, 0.8f);

    public override IEnumerator Run(DemoDirector demo)
    {
        demo.FirstPerson();
        var game = GameManager.Instance;
        var bulletTime = game.BulletTime;
        game.SetDifficulty(DifficultySettings.Difficulty.Easy);
        game.StartGame();
        demo.Info("Partie lancée : les fruits arrivent à vitesse normale.");
        yield return RealTime(2.5f, () => State(demo, game, bulletTime, "Vitesse normale."));

        demo.Place(demo.Spawner.bonusFruitPrefab, Target);
        yield return RealTime(0.5f, () => State(demo, game, bulletTime, "Fruit bonus (variante de la pomme rouge, tirée du pool)."));
        demo.Shot("bonus");
        yield return RealTimeSwing(demo, Target + new Vector3(0.5f, 0f, 0f), Target - new Vector3(0.5f, 0f, 0f), 0.35f);
        demo.Shot("declenchement");

        Throw(demo, demo.Fruit("Orange"), new Vector3(-0.45f, 0.9f, 1.1f));
        Throw(demo, demo.Fruit("Banana"), new Vector3(0.45f, 0.9f, 1.1f));
        yield return RealTime(0.6f, () => State(demo, game, bulletTime, "Bonus coupé : le monde ralentit, le sabre reste en temps réel."));
        yield return RealTimeSwing(demo, Target + new Vector3(-0.5f, 0.2f, 0f), Target + new Vector3(0.5f, -0.2f, 0f), 0.35f);
        demo.Shot("ralenti");
        yield return RealTime(0.4f, () => State(demo, game, bulletTime, "Ralenti en cours."));

        game.SetPaused(true);
        yield return RealTime(0.5f, () => State(demo, game, bulletTime, "Pause : timeScale 0, le ralenti est figé."));
        demo.Shot("pause");
        yield return RealTime(0.5f, () => State(demo, game, bulletTime, "Pause : timeScale 0, le ralenti est figé."));
        game.SetPaused(false);

        for (float t = 0f; bulletTime.Active && t < 6f; t += BulletTime.RealDeltaTime)
        {
            State(demo, game, bulletTime, "Reprise : le ralenti continue, puis revient progressivement à 1.");
            yield return null;
        }
        yield return RealTime(1f, () => State(demo, game, bulletTime, "Retour à la vitesse normale."));
        demo.Shot("retour");
        demo.Rig.Guard();
        if (game.IsGameRunning()) game.EndGame();
    }

    public override void Cleanup(DemoDirector demo) => GameManager.Instance.GoToMenu();

    static void State(DemoDirector demo, GameManager game, BulletTime bulletTime, string text) => demo.Info(
        $"{text}\ntimeScale {Time.timeScale:0.00} · fixedDeltaTime {Time.fixedDeltaTime * 1000f:0.0} ms · " +
        $"score {game.GetCurrentScore()} · temps restant {game.GetTimeRemaining():0.0} s" +
        (bulletTime.Paused ? " · PAUSE" : ""));

    // Fruit du pool lancé vers le haut devant le joueur : sa trajectoire montre le ralenti.
    static void Throw(DemoDirector demo, GameObject prefab, Vector3 body)
    {
        var body3d = demo.Place(prefab, body, 180f).GetComponent<Rigidbody>();
        body3d.useGravity = true;
        body3d.linearVelocity = demo.Rig.World(Quaternion.identity) * new Vector3(0f, 3.5f, 0f);
    }

    static IEnumerator RealTime(float seconds, System.Action everyFrame)
    {
        for (float t = 0f; t < seconds; t += BulletTime.RealDeltaTime)
        {
            everyFrame();
            yield return null;
        }
    }

    // Coup de sabre droit en temps réel : DemoDirector.Swing avance en temps de jeu, il serait ralenti.
    static IEnumerator RealTimeSwing(DemoDirector demo, Vector3 from, Vector3 to, float duration)
    {
        var rotation = demo.Rig.BladeTowards(false, new Vector3(0f, 0.15f, 1f));
        for (float t = 0f; t < duration; t += BulletTime.RealDeltaTime)
        {
            demo.Rig.SetBlade(false, Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration)), rotation);
            yield return null;
        }
        demo.Rig.SetBlade(false, to, rotation);
        yield return null;
        demo.Rig.Guard();
    }
}
