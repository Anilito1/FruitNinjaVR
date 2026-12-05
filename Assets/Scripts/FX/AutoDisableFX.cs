using System.Collections;
using UnityEngine;

[RequireComponent(typeof(ParticleSystem))]
public sealed class AutoDisableFX : MonoBehaviour
{
    [SerializeField, Min(0.01f)] float lifetime = 1.5f;

    ParticleSystem particles;
    ParticleSystem[] systems;
    Coroutine timer;
    WaitForSeconds wait;

    void Awake()
    {
        particles = GetComponent<ParticleSystem>();
        systems = GetComponentsInChildren<ParticleSystem>(true);
        wait = new WaitForSeconds(lifetime);
    }

    public void Play(Color? tint)
    {
        if (timer != null) StopCoroutine(timer);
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
        timer = StartCoroutine(ReturnWhenFinished());
    }

    IEnumerator ReturnWhenFinished()
    {
        yield return wait;
        timer = null;
        if (TryGetComponent(out PooledObject pooled))
            pooled.ReturnToPool();
        else
            Destroy(gameObject);
    }

    void OnDisable()
    {
        if (timer != null) StopCoroutine(timer);
        timer = null;
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }
}
