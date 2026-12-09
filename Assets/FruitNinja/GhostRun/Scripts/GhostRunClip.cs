using System;
using System.Collections.Generic;
using UnityEngine;

public enum GhostRunEventType { Spawn, Slice, Bomb }

// Événement horodaté de la manche. Spawn : apparition n° index (nom, position) ; Slice : coupe du
// fruit n° index (point relatif au fruit, normale du plan) ; Bomb : bombe touchée.
[Serializable]
public struct GhostRunEvent
{
    public float time;              // s depuis le début de la manche
    public GhostRunEventType type;
    public int index;               // n° d'apparition dans la manche (fruits et bombes)
    public string name;             // Spawn : nom de l'objet
    public Vector3 position;        // Spawn : position d'apparition ; Slice : point de coupe − position du fruit
    public Vector3 normal;          // Slice : normale du plan de coupe
}

// Journal d'une manche (Ghost Run) : extension du GestureClip de la Part 4. Les poses de la tête et
// des mains (frames, repère du joueur au départ) sont échantillonnées à 50 Hz ; s'y ajoutent les
// événements horodatés et la graine du spawner, qui redonne la même vague au rejeu.
public class GhostRunClip : GestureClip
{
    public int seed;
    public float sampleRate = 50f;
    public int score;                // score du joueur à la fin de la manche
    public List<GhostRunEvent> events = new List<GhostRunEvent>();

    // Pose interpolée à l'instant t. `cursor` mémorise la dernière image lue : la lecture avance
    // dans le journal au lieu de le parcourir depuis le début à chaque image (Evaluate).
    public GestureFrame EvaluateFrom(ref int cursor, float t)
    {
        int last = frames.Count - 1;
        if (cursor < 0 || cursor > last || frames[cursor].time > t) cursor = 0;
        while (cursor < last && frames[cursor + 1].time <= t) cursor++;
        if (cursor == last || t <= frames[cursor].time) return frames[cursor];
        GestureFrame a = frames[cursor], b = frames[cursor + 1];
        float u = (t - a.time) / Mathf.Max(b.time - a.time, 1e-5f);
        return new GestureFrame
        {
            time = t,
            head = Lerp(a.head, b.head, u),
            left = Lerp(a.left, b.left, u),
            right = Lerp(a.right, b.right, u),
            gripLeft = Mathf.Lerp(a.gripLeft, b.gripLeft, u),
            gripRight = Mathf.Lerp(a.gripRight, b.gripRight, u),
        };
    }

    static GesturePose Lerp(GesturePose a, GesturePose b, float u) => new GesturePose
    {
        position = Vector3.Lerp(a.position, b.position, u),
        rotation = Quaternion.Slerp(a.rotation, b.rotation, u),
    };

    public int Count(GhostRunEventType type)
    {
        int n = 0;
        foreach (var e in events) if (e.type == type) n++;
        return n;
    }
}
