using UnityEngine;

// A4 Bullet-time : couper le fruit bonus ralentit le monde (Time.timeScale), puis le rend
// progressivement. La durée se compte en temps réel : le joueur ressent 3 s de ralenti, et non
// 3 s de jeu (8,6 s réelles à ×0,35).
// fixedDeltaTime suit timeScale : la physique garde le même nombre de pas par seconde réelle.
// Les fruits ralentis restent fluides, et le sabre, qui bouge en temps réel avec la main, est
// testé aussi souvent contre les fruits qu'hors ralenti (sinon il traverserait un fruit entre
// deux pas). C5 d7.
// Seul ce composant écrit timeScale en jeu : la pause (timeScale 0) passe par SetPaused, et le
// ralenti reprend où il en était.
public class BulletTime : MonoBehaviour
{
    [SerializeField, Range(0.05f, 1f)] float slowScale = 0.35f;
    [SerializeField, Min(0f)] float holdDuration = 3f;      // s réelles à slowScale
    [SerializeField, Min(0.01f)] float recoverDuration = 0.6f; // s réelles pour revenir à 1

    float baseFixedDeltaTime;
    float elapsed = -1f; // s réelles depuis le déclenchement ; < 0 : inactif
    bool paused;

    // Durée réelle d'une frame. Avec Time.captureDeltaTime (banc à pas fixe, captures de démo),
    // unscaledDeltaTime reste le temps de la machine : le pas de capture tient lieu de temps réel.
    public static float RealDeltaTime => Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;

    public bool Active => elapsed >= 0f;
    public bool Paused => paused;
    public float Scale { get; private set; } = 1f;

    void Awake()
    {
        baseFixedDeltaTime = Time.fixedDeltaTime;
    }

    // Un 2e bonus pendant le ralenti relance la durée.
    public void Trigger()
    {
        elapsed = 0f;
        Apply(slowScale);
    }

    public void Stop()
    {
        elapsed = -1f;
        Apply(1f);
    }

    public void SetPaused(bool value)
    {
        paused = value;
        Apply(Scale);
    }

    void Update()
    {
        if (elapsed < 0f || paused) return;
        elapsed += RealDeltaTime;
        if (elapsed >= holdDuration + recoverDuration)
        {
            Stop();
            return;
        }
        float t = Mathf.Clamp01((elapsed - holdDuration) / recoverDuration);
        Apply(Mathf.Lerp(slowScale, 1f, t * t * (3f - 2f * t)));
    }

    void Apply(float scale)
    {
        Scale = scale;
        Time.timeScale = paused ? 0f : scale;
        Time.fixedDeltaTime = baseFixedDeltaTime * scale;
    }

    void OnDisable()
    {
        paused = false;
        Stop();
    }
}
