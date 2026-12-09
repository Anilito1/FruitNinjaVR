using UnityEngine;

// Estime le lacet du torse (rotation autour de la verticale), que ni le casque ni les contrôleurs ne mesurent.
// Combine la direction de la tête et celle des mains, ignore les petits écarts (zone morte), puis lisse (filtre 1 €).
[DefaultExecutionOrder(-100)]   // avant AvatarBodyDriver, qui lit CurrentYaw dans son Update
public class TorsoYawSource : MonoBehaviour
{
    [SerializeField] Transform head;              // Main Camera
    [SerializeField] Transform leftController;
    [SerializeField] Transform rightController;

    [Header("Estimation")]
    [Tooltip("Part de la direction des mains dans la direction du torse (0 : tête seule).")]
    [SerializeField, Range(0f, 1f)] float handsWeight = 0.4f;
    [Tooltip("Écart toléré entre le torse et la direction estimée avant que le torse ne tourne (degrés).")]
    [SerializeField, Range(0f, 60f)] float deadZone = 25f;

    [Header("Filtre 1 €")]
    [SerializeField] bool useFilter = true;
    [SerializeField] float minCutoff = 1f;   // Hz
    [SerializeField] float beta = 0.01f;     // angles en degrés : beta reste petit

    [Header("Mesure (lecture seule en Play mode)")]
    [Tooltip("Vitesse angulaire moyenne du torse sur environ 1 s (°/s).")]
    [SerializeField] float meanYawSpeed;

    public float CurrentYaw { get; private set; }
    public float EstimatedYaw { get; private set; }   // tête + mains, avant zone morte et filtre
    public float TargetYaw => target;                 // après zone morte, avant filtre

    float target;          // direction visée par le torse, en angle « déroulé » : pas de saut à ±180°
    OneEuroFilter filter;
    bool filterWasUsed;

    // Torse réaligné sur la direction estimée à la prochaine image, sans historique ni zone morte.
    public void Recenter() => filter = null;

    void Update()
    {
        float desired = EstimatedYaw = DesiredYaw();
        if (filter == null)
        {
            filter = new OneEuroFilter(minCutoff, beta);
            target = desired;
            CurrentYaw = desired;
        }

        // Zone morte : le torse ne tourne que si l'écart dépasse deadZone, et juste assez pour revenir à la limite.
        // Mathf.DeltaAngle gère le passage de 180° à -180° : target reste un angle déroulé.
        float gap = Mathf.DeltaAngle(target, desired);
        if (Mathf.Abs(gap) > deadZone) target += gap - Mathf.Sign(gap) * deadZone;

        float previous = CurrentYaw;
        if (useFilter)
        {
            if (!filterWasUsed)   // filtre réactivé en Play mode : repartir de la valeur actuelle
            {
                filter.Reset();
                filter.Filter(CurrentYaw, 0f);
            }
            filter.minCutoff = minCutoff;          // réglages modifiables en Play mode
            filter.beta = beta;
            CurrentYaw = filter.Filter(target, Time.deltaTime);
        }
        else
        {
            CurrentYaw = target;
        }
        filterWasUsed = useFilter;

        // Mesure : moyenne glissante de la vitesse angulaire, constante de temps d'environ 1 s.
        float speed = Mathf.Abs(CurrentYaw - previous) / Mathf.Max(Time.deltaTime, 1e-4f);
        meanYawSpeed = Mathf.Lerp(meanYawSpeed, speed, 1f - Mathf.Exp(-Time.deltaTime));
    }

    // Direction estimée du torse : celle de la tête, tirée vers celle des mains quand elles sont devant.
    float DesiredYaw()
    {
        float headYaw = AvatarBodyDriver.HeadYaw(head);
        Vector3 headForward = Quaternion.Euler(0f, headYaw, 0f) * Vector3.forward;

        Vector3 toHands = (leftController.position + rightController.position) * 0.5f - head.position;
        toHands.y = 0f;
        // Mains trop proches de l'axe de la tête, ou derrière elle : leur direction n'est pas fiable.
        if (toHands.magnitude < 0.15f || Vector3.Dot(toHands, headForward) <= 0f) return headYaw;

        float handsYaw = Mathf.Atan2(toHands.x, toHands.z) * Mathf.Rad2Deg;
        return headYaw + handsWeight * Mathf.DeltaAngle(headYaw, handsYaw);
    }
}
