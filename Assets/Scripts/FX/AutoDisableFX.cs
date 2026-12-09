using UnityEngine;

[RequireComponent(typeof(ParticleSystem))]
public sealed class AutoDisableFX : MonoBehaviour
{
    [SerializeField, Min(0.01f)] float lifetime = 1.5f;

    ParticleSystem particles;
    ParticleSystem[] systems;
    // Retour au pool à Time.time >= returnAt (< 0 : rien en cours). Un minuteur dans Update plutôt
    // qu'une coroutine par lecture : StartCoroutine allouait 64 o à chaque jus, donc à chaque coupe.
    // Temps de jeu, comme l'ancien WaitForSeconds : figé en pause, ralenti par le bullet-time.
    float returnAt = -1f;

    void Awake()
    {
        particles = GetComponent<ParticleSystem>();
        systems = GetComponentsInChildren<ParticleSystem>(true);
    }

    public void Play(Color? tint)
    {
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (tint.HasValue)
        {
            foreach (ParticleSystem system in systems)
            {
                var main = system.main;
                Color color = tint.Value;
                color.a = main.startColor.color.a;
                main.startColor = color;
            }
        }
        particles.Play(true);
        returnAt = Time.time + lifetime;
    }

    void Update()
    {
        if (returnAt < 0f || Time.time < returnAt) return;
        returnAt = -1f;
        if (TryGetComponent(out PooledObject pooled))
            pooled.ReturnToPool();
        else
            Destroy(gameObject);
    }

    void OnDisable()
    {
        returnAt = -1f;
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }
}
