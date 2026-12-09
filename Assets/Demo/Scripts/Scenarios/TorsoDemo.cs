using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Lacet du torse (facultatif Part 4) : tête et mains tremblent (bruit de tracking injecté), le torse
// suit la tête tirée vers les mains, avec une zone morte puis un filtre 1 €.
// Avec -demoOut, chaque image est enregistrée dans torse-lacet.csv : lacet brut de la tête, estimé
// (tête + mains), après zone morte (non filtré) et filtré, en degrés dans le repère du joueur.
public class TorsoDemo : DemoScenario
{
    public override string Id => "torse";
    public override string Title => "Torse : lacet tête + mains, zone morte, filtre 1 €";
    public override string Origin => "Part 4, facultatif";
    public override float Duration => 18f;

    const float HeadNoise = 1.5f;      // écart-type du bruit sur le lacet de la tête (°)
    const float HeadTremor = 1f;       // amplitude du tremblement à 6 Hz (°)
    const float HandNoise = 0.01f;     // écart-type du bruit sur la position des mains (m)
    static readonly Vector3 Eyes = new Vector3(0f, 1.65f, 0f);

    // Phases : fin (s), nom, capture (null : aucune), lacet de la tête au début et à la fin,
    // lacet des mains par rapport à la tête au début et à la fin (°).
    static readonly (float end, string name, string shot, float headFrom, float headTo, float handsFrom, float handsTo)[] Phases =
    {
        (3f, "repos", "repos", 0f, 0f, 0f, 0f),
        (9f, "rotation-lente", "rotation-lente", 0f, 100f, 0f, 0f),
        (11f, "arret", null, 100f, 100f, 0f, 0f),
        (11.4f, "retour-rapide", null, 100f, 0f, 0f, 0f),
        (13.5f, "arret", "apres-retour", 0f, 0f, 0f, 0f),
        (14.5f, "mains", null, 0f, 30f, 0f, 60f),
        (17.5f, "mains", "mains", 30f, 30f, 60f, 60f),
    };

    System.Random random;
    StringBuilder csv;

    public override IEnumerator Run(DemoDirector demo)
    {
        var rig = demo.Rig;
        var torso = Object.FindFirstObjectByType<TorsoYawSource>();
        if (torso == null) throw new System.InvalidOperationException("TorsoYawSource absent de la scène");
        random = new System.Random(42);
        csv = new StringBuilder("t_s;phase;head_yaw_deg;estimated_yaw_deg;target_yaw_deg;filtered_yaw_deg\n");
        demo.HideMenu();
        demo.ThirdPerson(new Vector3(0f, 3.2f, 1.6f), new Vector3(0f, 1.0f, 0f), 50f);

        // Départ aligné : pose de repos, puis torse recentré (la démo précédente a pu le laisser tourné).
        Pose(rig, 0f, 0f);
        yield return null;
        yield return null;
        torso.Recenter();
        yield return null;

        float start = Time.time, previousEnd = 0f;
        foreach (var phase in Phases)
        {
            demo.Info(Caption(phase.name));
            float length = phase.end - previousEnd;
            bool shot = false;
            for (float t = Time.time - start; t < phase.end; t = Time.time - start)
            {
                float k = Mathf.SmoothStep(0f, 1f, (t - previousEnd) / length);
                float headYaw = Mathf.Lerp(phase.headFrom, phase.headTo, k);
                Pose(rig, headYaw + Noise(t), headYaw + Mathf.Lerp(phase.handsFrom, phase.handsTo, k));
                Record(rig, torso, t, phase.name);
                if (!shot && phase.shot != null && t - previousEnd >= length * 0.7f) { demo.Shot(phase.shot); shot = true; }
                yield return null;
            }
            previousEnd = phase.end;
        }

        if (demo.OutDir != null)
            File.WriteAllText(Path.Combine(demo.OutDir, "torse-lacet.csv"), csv.ToString());
    }

    static string Caption(string phase) => phase switch
    {
        "repos" => "Repos : la tête tremble (bruit de tracking), la zone morte de 25° garde le torse immobile.",
        "rotation-lente" => "Rotation lente de la tête jusqu'à 100° : le torse suit au-delà de la zone morte, filtré.",
        "retour-rapide" => "Retour rapide à 0° en 0,4 s : le filtre 1 € relève sa coupure avec la vitesse.",
        "mains" => "Tête à 30°, mains à 90° : le torse est tiré vers les mains (poids 0,4).",
        _ => "Arrêt.",
    };

    // Tête au lacet `headYaw`, mains devant la poitrine dans la direction `handsYaw`, avec bruit.
    void Pose(DemoRig rig, float headYaw, float handsYaw)
    {
        rig.SetHead(Eyes, Quaternion.Euler(0f, headYaw, 0f));
        var hands = Quaternion.Euler(0f, handsYaw, 0f);
        var grip = hands * Quaternion.Euler(-35f, 0f, 0f);
        rig.SetHand(true, hands * new Vector3(-0.2f, 1.15f, 0.4f) + HandJitter(), grip);
        rig.SetHand(false, hands * new Vector3(0.2f, 1.15f, 0.4f) + HandJitter(), grip);
    }

    float Noise(float t) => HeadNoise * Gaussian() + HeadTremor * Mathf.Sin(2f * Mathf.PI * 6f * t);

    Vector3 HandJitter() => HandNoise * new Vector3(Gaussian(), Gaussian(), Gaussian());

    float Gaussian()
    {
        double u = 1.0 - random.NextDouble(), v = random.NextDouble();
        return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u)) * System.Math.Cos(2.0 * System.Math.PI * v));
    }

    // Lacets dans le repère du joueur. La pose écrite à cette image n'atteint la caméra qu'à la
    // suivante : la ligne décrit ce que TorsoYawSource a lu et calculé à cette image.
    void Record(DemoRig rig, TorsoYawSource torso, float t, string phase)
    {
        float origin = rig.Origin.eulerAngles.y;
        string Yaw(float world) => Mathf.DeltaAngle(origin, world).ToString("0.###", CultureInfo.InvariantCulture);
        csv.Append(t.ToString("0.000", CultureInfo.InvariantCulture)).Append(';').Append(phase).Append(';')
           .Append(Yaw(AvatarBodyDriver.HeadYaw(rig.Head))).Append(';').Append(Yaw(torso.EstimatedYaw)).Append(';')
           .Append(Yaw(torso.TargetYaw)).Append(';').Append(Yaw(torso.CurrentYaw)).Append('\n');
    }
}
