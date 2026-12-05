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

    float target;          // direction visée par le torse, en angle « déroulé » : pas de saut à ±180°
    OneEuroFilter filter;
    bool filterWasUsed;

    void Update()
    {
        float desired = DesiredYaw();
        if (filter == null)
        {
            filter = new OneEuroFilter(minCutoff, beta);
            target = desired;
            CurrentYaw = desired;
        }

        // Zone morte : le torse ne tourne que si l'écart dépasse deadZone, et juste assez pour revenir à la limite.
        // TODO 2 : si l'écart entre target et desired dépasse deadZone, avancer target juste assez
        //   pour ramener l'écart à deadZone. Calculez l'écart avec Mathf.DeltaAngle(target, desired),
        //   qui gère le passage de 180° à -180°.
        target = desired;   // provisoire, sans zone morte : à remplacer par le TODO 2

        float previous = CurrentYaw;
        if (useFilter)
        {
            if (!filterWasUsed) filter.Reset();   // filtre réactivé en Play mode : repartir de la valeur actuelle
            filter.minCutoff = minCutoff;          // réglages modifiables en Play mode
            filter.beta = beta;
            CurrentYaw = target;   // TODO 3 : remplacer par la valeur filtrée de target (filter.Filter, pas de temps Time.deltaTime)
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

        // TODO 1 : tirer la direction du torse vers celle des mains.
        //   a. toHands = milieu des deux contrôleurs − position de la tête, projeté à l'horizontale (y = 0).
        //   b. Si toHands mesure moins de 0,15 m ou pointe vers l'arrière (Vector3.Dot avec headForward <= 0),
        //      renvoyer headYaw : la direction des mains n'est pas fiable.
        //   c. Sinon : handsYaw = Mathf.Atan2(toHands.x, toHands.z) en degrés,
        //      et renvoyer headYaw + handsWeight × Mathf.DeltaAngle(headYaw, handsYaw).
        return headYaw;
    }
}
