using UnityEngine;

// Filtre 1 € (Casiez, Roussel et Vogel, CHI 2012) : un passe-bas du premier ordre
// dont la fréquence de coupure augmente avec la vitesse du signal.
// Signal lent : coupure basse, donc moins de tremblement.
// Signal rapide : coupure haute, donc moins de retard.
public class OneEuroFilter
{
    public float minCutoff;   // Hz, > 0 : la baisser réduit le tremblement à basse vitesse
    public float beta;        // >= 0 : l'augmenter réduit le retard à haute vitesse
    public float dCutoff;     // Hz : coupure du filtre de la dérivée (1 Hz convient en général)

    float previous;           // dernière valeur filtrée
    float previousDerivative; // dernière dérivée filtrée
    bool initialized;

    public OneEuroFilter(float minCutoff = 1f, float beta = 0f, float dCutoff = 1f)
    {
        this.minCutoff = minCutoff;
        this.beta = beta;
        this.dCutoff = dCutoff;
    }

    // Coefficient de lissage d'un passe-bas de coupure « cutoff » (Hz) pour un pas de temps « dt » (s).
    static float Alpha(float cutoff, float dt)
    {
        float tau = 1f / (2f * Mathf.PI * cutoff);
        return 1f / (1f + tau / dt);
    }

    public float Filter(float value, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            previous = value;
            previousDerivative = 0f;
            return value;
        }
        if (dt <= 0f) return previous;

        // 1. Vitesse estimée, puis lissée avec une coupure fixe.
        float derivative = (value - previous) / dt;
        float aD = Alpha(dCutoff, dt);
        previousDerivative = aD * derivative + (1f - aD) * previousDerivative;

        // 2. Coupure adaptée à la vitesse, puis lissage de la valeur.
        float cutoff = Mathf.Max(1e-3f, minCutoff + beta * Mathf.Abs(previousDerivative));
        float a = Alpha(cutoff, dt);
        previous = a * value + (1f - a) * previous;
        return previous;
    }

    // Repart de la prochaine valeur reçue, sans lissage avec l'historique.
    public void Reset() => initialized = false;
}
