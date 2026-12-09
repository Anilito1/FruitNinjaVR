using System.Collections;
using UnityEngine;

// Avatar du joueur (Part 4) : calibration en T, IK des bras et de la tête sur le casque et les
// manettes simulés, mains pilotées par la prise (action XRI « Select Value »), puis ghost tutoriel.
public class AvatarDemo : DemoScenario
{
    public override string Id => "avatar";
    public override string Title => "Avatar : calibration, IK, prise des mains et ghost tutoriel";
    public override string Origin => "Part 4";
    public override float Duration => 26f;

    static readonly Vector3 Eyes = new Vector3(0f, 1.65f, 0f);

    public override IEnumerator Run(DemoDirector demo)
    {
        var rig = demo.Rig;
        var body = GameObject.Find("PlayerAvatar").GetComponent<AvatarBodyDriver>();
        demo.ThirdPerson(new Vector3(0.9f, 1.45f, 2.3f), new Vector3(0f, 1.1f, 0f), 50f);

        demo.Info("Calibration : bras tendus en T, l'avatar est mis à l'échelle de la hauteur des yeux (1,65 m).");
        yield return Move(rig, 1f, new Vector3(-0.75f, 1.45f, 0.05f), Quaternion.LookRotation(Vector3.left),
                          new Vector3(0.75f, 1.45f, 0.05f), Quaternion.LookRotation(Vector3.right), 0f, 0f, 1f);
        yield return new WaitForSeconds(0.5f);
        body.Calibrate();
        yield return new WaitForSeconds(0.5f);
        demo.Info($"Calibration : yeux à 1,65 m, échelle de l'avatar {body.transform.localScale.x:0.000}.");
        demo.Shot("calibration");
        yield return new WaitForSeconds(1f);

        demo.Info("IK : les mains suivent les manettes, la tête suit le casque (lacet du torse lissé).");
        var guard = Quaternion.Euler(-35f, 0f, 0f);
        yield return Move(rig, 1f, new Vector3(-0.22f, 1.1f, 0.35f), guard, new Vector3(0.22f, 1.1f, 0.35f), guard, 0f, 0f, 1f);
        yield return Move(rig, 1.2f, new Vector3(-0.35f, 1.75f, 0.3f), Quaternion.Euler(-80f, 0f, 0f),
                          new Vector3(0.45f, 1.0f, 0.45f), Quaternion.Euler(10f, 30f, 0f), 0f, 35f, 1f);
        demo.Shot("ik");
        yield return new WaitForSeconds(0.6f);
        yield return Move(rig, 1.2f, new Vector3(-0.22f, 1.1f, 0.35f), guard, new Vector3(0.22f, 1.1f, 0.35f), guard, 35f, -30f, 1f);
        yield return Move(rig, 0.8f, new Vector3(-0.22f, 1.1f, 0.35f), guard, new Vector3(0.22f, 1.1f, 0.35f), guard, -30f, 0f, 1f);

        demo.ThirdPerson(new Vector3(0.55f, 1.3f, 0.95f), new Vector3(0f, 1.1f, 0.3f), 40f);
        demo.Info("Prise : la gâchette de grip ouvre et ferme les mains (paramètres GripL / GripR de l'Animator).");
        yield return Move(rig, 0.5f, new Vector3(-0.22f, 1.1f, 0.35f), guard, new Vector3(0.22f, 1.1f, 0.35f), guard, 0f, 0f, 0f);
        yield return new WaitForSeconds(0.6f);
        demo.Shot("main-ouverte");
        yield return Move(rig, 0.5f, new Vector3(-0.22f, 1.1f, 0.35f), guard, new Vector3(0.22f, 1.1f, 0.35f), guard, 0f, 0f, 1f);
        yield return new WaitForSeconds(0.6f);
        demo.Shot("main-fermee");

        var ghost = Object.FindFirstObjectByType<GesturePlayer>();
        demo.ThirdPerson(new Vector3(1.6f, 1.6f, 1.9f), new Vector3(0f, 1.1f, 0.2f), 50f);
        demo.Info("Ghost tutoriel : le geste enregistré (GestureClip) est rejoué par un avatar fantôme, à l'échelle du joueur.");
        ghost.Play();
        yield return demo.WithShots(null, 9f, null, (2f, "ghost-1"), (5f, "ghost-2"));
    }

    // Déplace mains et tête de la pose courante vers la pose cible (lacet de la tête en degrés).
    static IEnumerator Move(DemoRig rig, float duration, Vector3 left, Quaternion leftRotation, Vector3 right,
                            Quaternion rightRotation, float yawFrom, float yawTo, float grip)
    {
        var leftStart = rig.Body(rig.Left.position);
        var rightStart = rig.Body(rig.Right.position);
        var leftStartRotation = Quaternion.Inverse(rig.Origin.rotation) * rig.Left.rotation;
        var rightStartRotation = Quaternion.Inverse(rig.Origin.rotation) * rig.Right.rotation;
        for (float t = 0f; t <= duration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / duration);
            rig.SetHead(Eyes, Quaternion.Euler(0f, Mathf.Lerp(yawFrom, yawTo, k), 0f));
            rig.SetHand(true, Vector3.Lerp(leftStart, left, k), Quaternion.Slerp(leftStartRotation, leftRotation, k), grip);
            rig.SetHand(false, Vector3.Lerp(rightStart, right, k), Quaternion.Slerp(rightStartRotation, rightRotation, k), grip);
            yield return null;
        }
        rig.SetHead(Eyes, Quaternion.Euler(0f, yawTo, 0f));
        rig.SetHand(true, left, leftRotation, grip);
        rig.SetHand(false, right, rightRotation, grip);
    }
}
