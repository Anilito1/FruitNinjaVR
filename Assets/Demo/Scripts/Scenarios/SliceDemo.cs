using System.Collections;
using UnityEngine;

// Coupe de maillage (Part 1) : trois fruits immobiles, un coup de sabre horizontal les tranche.
// Ralenti ×0,3 du monde pendant le coup ; le sabre garde sa vitesse réelle, comme en bullet-time (A4).
// La lame traverse les fruits entre 0,5 et 0,8 s réelles après le départ (0,15 à 0,25 s de jeu),
// puis les morceaux se dissolvent en 0,4 s de jeu.
public class SliceDemo : DemoScenario
{
    public override string Id => "coupe";
    public override string Title => "Coupe des fruits (découpe du maillage)";
    public override string Origin => "Part 1";
    public override float Duration => 9f;

    static readonly string[] Trio = { "RedApple", "Orange", "Banana" };

    public override IEnumerator Run(DemoDirector demo)
    {
        demo.ThirdPerson(new Vector3(1.1f, 1.55f, 1.55f), new Vector3(-0.05f, 1.3f, 0.75f), 45f);
        for (int i = 0; i < 3; i++) demo.Place(demo.Fruit(Trio[i]), new Vector3(-0.3f + 0.3f * i, 1.3f, 0.8f));
        demo.Info("Trois fruits du pool, immobiles. Coup de sabre droit à 1,5 m/s (ralenti ×0,3).");
        yield return new WaitForSeconds(1.5f);
        demo.Shot("avant");
        yield return null;
        Time.timeScale = 0.3f;
        var swing = demo.Swing(false, new Vector3(0.6f, 1.3f, 0.8f), new Vector3(-0.6f, 1.3f, 0.8f), new Vector3(0f, 0.15f, 1f), 0.8f);
        yield return demo.WithShots(swing, 1.2f, null, (0.2f, "coupe-1"), (0.3f, "coupe-2"), (0.45f, "coupe-3"));
        Time.timeScale = 1f;
        demo.Info("Chaque fruit est coupé selon le plan de la lame : deux maillages générés, faces de coupe comprises.");
    }
}
