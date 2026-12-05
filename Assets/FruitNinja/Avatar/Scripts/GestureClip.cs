using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct GesturePose
{
    public Vector3 position;     // m, dans le repère du geste
    public Quaternion rotation;
}

[Serializable]
public struct GestureFrame
{
    public float time;                   // s depuis le début du geste
    public GesturePose head, left, right;
    public float gripLeft, gripRight;    // fermeture des mains, de 0 à 1
}

// Geste enregistré : poses de la tête et des deux contrôleurs, et fermeture des mains, image par image.
// Les poses sont exprimées dans le repère du geste : origine au sol sous la tête au départ,
// axe avant selon le regard au départ. Un asset par geste.
[CreateAssetMenu(menuName = "Fruit Ninja/Geste enregistré")]
public class GestureClip : ScriptableObject
{
    [Tooltip("Hauteur des yeux de la personne enregistrée (m) : sert à mettre le geste à l'échelle du joueur.")]
    public float eyeHeight = 1.6f;
    public List<GestureFrame> frames = new List<GestureFrame>();

    public float Duration => frames.Count > 0 ? frames[frames.Count - 1].time : 0f;

    // Pose interpolée à l'instant t, bornée au début et à la fin du geste.
    public GestureFrame Evaluate(float t)
    {
        if (frames.Count == 0) return default;
        if (t <= frames[0].time) return frames[0];
        if (t >= Duration) return frames[frames.Count - 1];

        int i = 1;
        while (frames[i].time < t) i++;   // première image enregistrée après t
        GestureFrame a = frames[i - 1], b = frames[i];
        float u = (t - a.time) / Mathf.Max(b.time - a.time, 1e-5f);
        return Lerp(a, b, u);
    }

    static GestureFrame Lerp(GestureFrame a, GestureFrame b, float u) => new GestureFrame
    {
        time = Mathf.Lerp(a.time, b.time, u),
        head = Lerp(a.head, b.head, u),
        left = Lerp(a.left, b.left, u),
        right = Lerp(a.right, b.right, u),
        gripLeft = Mathf.Lerp(a.gripLeft, b.gripLeft, u),
        gripRight = Mathf.Lerp(a.gripRight, b.gripRight, u),
    };

    // Interpolation entre deux poses : linéaire pour la position, sphérique pour la rotation.
    static GesturePose Lerp(GesturePose a, GesturePose b, float u) => new GesturePose
    {
        position = Vector3.Lerp(a.position, b.position, u),
        rotation = Quaternion.Slerp(a.rotation, b.rotation, u),
    };

    // Lissage a posteriori : moyenne glissante centrée sur les positions.
    // Elle utilise aussi les images suivantes, donc n'introduit aucun retard :
    // impossible en temps réel, possible sur un geste déjà enregistré.
    public void SmoothPositions(int halfWindow)
    {
        if (halfWindow <= 0 || frames.Count < 3) return;
        GestureFrame[] source = frames.ToArray();
        for (int i = 0; i < source.Length; i++)
        {
            int from = Mathf.Max(0, i - halfWindow);
            int to = Mathf.Min(source.Length - 1, i + halfWindow);
            Vector3 h = Vector3.zero, l = Vector3.zero, r = Vector3.zero;
            for (int k = from; k <= to; k++)
            {
                h += source[k].head.position;
                l += source[k].left.position;
                r += source[k].right.position;
            }
            float n = to - from + 1;
            GestureFrame f = frames[i];
            f.head.position = h / n;
            f.left.position = l / n;
            f.right.position = r / n;
            frames[i] = f;
        }
    }
}
