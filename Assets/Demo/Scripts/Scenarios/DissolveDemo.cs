using System.Collections;
using UnityEngine;

// Dissolution des morceaux (shader de la Part 3) : gros plan au ralenti (×0,15) sur un fruit coupé.
public class DissolveDemo : DemoScenario
{
    public override string Id => "dissolution";
    public override string Title => "Dissolution des morceaux coupés (ralenti ×0,15)";
    public override string Origin => "Part 3";
    public override float Duration => 4f;

    public override IEnumerator Run(DemoDirector demo)
    {
        var at = new Vector3(0f, 1.3f, 0.8f);
        demo.HideMenu();
        demo.ThirdPerson(new Vector3(0.35f, 1.42f, 1.35f), at, 35f);
        demo.Place(demo.Fruit("Orange"), at, 10f);
        demo.Info("Shader de dissolution (bruit + bord lumineux) lancé à la coupe, durée 0,4 s.");
        yield return new WaitForSeconds(0.8f);
        Time.timeScale = 0.15f;
        // La lame passe le fruit 0,5 s réelle après le départ du coup (élan 0,25 s + mi-course), soit 0,075 s de jeu.
        var swing = demo.Swing(false, at + new Vector3(0.45f, 0f, 0f), at - new Vector3(0.45f, 0f, 0f), new Vector3(0f, 0.15f, 1f), 0.5f);
        yield return demo.WithShots(swing, 0.7f, null, (0.15f, "debut"), (0.27f, "milieu"), (0.4f, "fin"));
        Time.timeScale = 1f;
    }
}
