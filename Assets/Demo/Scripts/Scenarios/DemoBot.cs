using System.Collections;
using System.Linq;
using UnityEngine;

// Joueur automatique des démos de partie : vise le fruit le plus proche à portée (position
// prédite à mi-coup) et le tranche avec le vrai sabre. Les bombes sont évitées.
// `pause` : temps mort après chaque coup (joueur plus lent, duel du Ghost Run).
public static class DemoBot
{
    const float Lead = 0.5f; // s entre le départ du coup (élan compris) et le passage de la lame

    public static IEnumerator Play(DemoDirector demo, float pause = 0f)
    {
        var gravity = Physics.gravity * demo.Spawner.gravityScale;
        while (true)
        {
            var target = Object.FindObjectsByType<FruitController>(FindObjectsSortMode.None)
                .Where(f => !f.WasSliced && !f.TryGetComponent(out BombController _) && f.TryGetComponent(out Rigidbody _))
                .Select(f =>
                {
                    var rb = f.GetComponent<Rigidbody>();
                    var g = rb.useGravity ? gravity : Vector3.zero;
                    return demo.Rig.Body(rb.position + rb.linearVelocity * Lead + 0.5f * Lead * Lead * g);
                })
                .Where(InReach)
                .OrderBy(p => p.sqrMagnitude)
                .Cast<Vector3?>()
                .FirstOrDefault();
            if (target == null)
            {
                yield return null;
                continue;
            }
            var at = target.Value;
            bool left = at.x < 0f;
            var sweep = new Vector3(left ? -0.4f : 0.4f, 0f, 0f);
            // Lame presque verticale : elle couvre ~0,8 m de hauteur, les fruits montent et descendent vite.
            yield return demo.Swing(left, at + sweep, at - sweep, new Vector3(0f, 1f, 0.35f), 0.5f);
            if (pause > 0f) yield return new WaitForSeconds(pause);
        }
    }

    static bool InReach(Vector3 body) =>
        body.y > 0.9f && body.y < 1.9f && body.z > 0.4f && body.z < 1.3f && Mathf.Abs(body.x) < 0.9f;
}
