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
        // La lame passe le fruit vers 0,5 s après le départ du coup (élan 0,25 s + mi-course).
        var swing = demo.Swing(false, at + new Vector3(0.45f, 0f, 0f), at - new Vector3(0.45f, 0f, 0f), new Vector3(0f, 0.15f, 1f), 0.5f);
        yield return demo.WithShots(swing, 1.1f, null, (0.58f, "debut"), (0.7f, "milieu"), (0.82f, "fin"));
        Time.timeScale = 1f;
    }
}
