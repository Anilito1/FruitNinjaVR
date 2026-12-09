using System.Collections;
using UnityEngine;

// Bombe lisible (Part 3) : pulsation selon la distance, silhouette X-ray derrière un fruit,
// trois touches au sabre puis explosion et flash plein écran (vue casque).
public class BombDemo : DemoScenario
{
    public override string Id => "bombe";
    public override string Title => "Bombe : pulsation, X-ray, explosion et flash";
    public override string Origin => "Part 3";
    public override float Duration => 16f;

    public override IEnumerator Run(DemoDirector demo)
    {
        demo.FirstPerson();
        var bomb = demo.Place(demo.BombPrefab, new Vector3(0.15f, 1.55f, 3f), 20f);
        var body = bomb.GetComponent<Rigidbody>();
        body.isKinematic = true;
        demo.Info("La bombe approche : sa pulsation s'accélère quand elle se rapproche du joueur.");
        var far = new Vector3(0.15f, 1.55f, 3f);
        var near = new Vector3(0f, 1.42f, 0.75f);
        demo.Shot("loin");
        for (float t = 0f; t < 3.5f; t += Time.deltaTime)
        {
            bomb.transform.position = demo.Rig.World(Vector3.Lerp(far, near, Mathf.SmoothStep(0f, 1f, t / 3.5f)));
            yield return null;
        }
        demo.Shot("proche");

        // Silhouette X-ray : la bombe passe derrière un fruit (feature Render Objects BombXRay).
        var fruit = demo.Place(demo.Fruit("Banana"), new Vector3(0f, 1.6f, 0.45f), 0f);
        fruit.GetComponent<Rigidbody>().isKinematic = true;
        bomb.transform.position = demo.Rig.World(new Vector3(0f, 1.57f, 1.4f));
        demo.Info("Derrière un fruit, la bombe reste visible : silhouette X-ray (Render Objects, test de profondeur inversé).");
        yield return new WaitForSeconds(2f);
        demo.Shot("xray");
        fruit.transform.position = demo.Rig.World(new Vector3(0f, -5f, 0f));
        bomb.transform.position = demo.Rig.World(near);
        yield return new WaitForSeconds(0.5f);

        demo.Info("Trois touches au sabre : la 3e fait exploser la bombe.");
        var controller = bomb.GetComponent<BombController>();
        float explodedAt = -1f;
        System.Action onExploded = () => { explodedAt = Time.time; Debug.Log($"[Demo] Explosion à t = {explodedAt:0.000} s"); };
        controller.OnBombExploded += onExploded;
        for (int i = 0; i < 3; i++)
        {
            bool left = i == 1;
            float side = left ? -1f : 1f;
            yield return demo.Swing(left, near + new Vector3(0.45f * side, 0f, 0f), near - new Vector3(0.45f * side, 0f, 0f), new Vector3(0f, 0.2f, 1f), 0.5f);
            if (i < 2) yield return new WaitForSeconds(0.5f);
        }
        controller.OnBombExploded -= onExploded;
        if (explodedAt < 0f) throw new System.InvalidOperationException("la bombe n'a pas explosé après 3 touches");
        // Tremblement 0,8 s, explosion (FX), puis flash blanc plein écran : quad créé devant la
        // caméra du casque, opaque 0,1 s puis fondu en 0,5 s sur l'explosion.
        GameObject flash = null;
        while ((flash == null || !flash.activeInHierarchy) && Time.time - explodedAt < 3f)
        {
            flash = GameObject.Find("DynamicFlashQuad");
            yield return null;
        }
        if (flash == null) throw new System.InvalidOperationException("pas de flash après l'explosion");
        yield return null;
        demo.Shot("flash");
        yield return new WaitForSeconds(0.35f);
        demo.Shot("flash-fondu");
    }
}
