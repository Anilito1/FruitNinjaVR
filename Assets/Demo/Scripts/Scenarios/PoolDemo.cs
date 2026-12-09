using System.Collections;
using System.Linq;
using System.Text;
using UnityEngine;

// Pooling et Addressables (Part 2) : vraie partie jouée par DemoBot ; les compteurs des pools
// montrent que les fruits, bombes, morceaux et FX sont réutilisés, sans nouvelle instanciation.
public class PoolDemo : DemoScenario
{
    public override string Id => "pooling";
    public override string Title => "Pooling des objets et préchargement Addressables";
    public override string Origin => "Part 2";
    public override float Duration => 30f;

    public override IEnumerator Run(DemoDirector demo)
    {
        demo.ThirdPerson(new Vector3(2.2f, 2.3f, -1.2f), new Vector3(0f, 1.3f, 1.6f), 55f);
        GameManager.Instance.SetDifficulty(DifficultySettings.Difficulty.Easy);
        GameManager.Instance.StartGame();
        yield return demo.WithShots(DemoBot.Play(demo), 28f, () => demo.Info(Counters()),
                                    (6f, "debut"), (15f, "milieu"), (26f, "fin"));
    }

    public override void Cleanup(DemoDirector demo) => GameManager.Instance.GoToMenu();

    static string Counters()
    {
        var text = new StringBuilder("Pool : créés / réutilisés / en jeu / en réserve / pic\n");
        foreach (var pool in PoolRegistry.Pools.Where(p => p != null).OrderBy(p => p.PoolName))
            text.AppendLine($"  {pool.PoolName} : {pool.Created} / {pool.Reused} / {pool.InUse} / {pool.IdleCount} / {pool.PeakInUse}");
        text.AppendLine($"Total : {PoolRegistry.TotalCreated} créés, {PoolRegistry.TotalReused} réutilisations · " +
                        $"objets de jeu actifs {PoolManager.Instance.CurrentActiveObjects}" +
                        (PoolManager.Instance.CanSpawn ? "" : " (plafond atteint)"));
        var loader = AssetLoader.Instance;
        text.Append($"Addressables : label {AssetLoader.PlatformLabel}, préchargé avant la partie" +
                    (loader.UsedFallback ? " (repli sur les références directes)" : ""));
        return text.ToString();
    }
}
