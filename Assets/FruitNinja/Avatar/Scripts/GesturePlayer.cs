using UnityEngine;
using UnityEngine.Animations.Rigging;

// Rejoue un geste enregistré sur l'avatar fantôme, superposé au joueur et mis à sa taille.
// Option : mesure l'écart entre les mains du joueur et celles du ghost, et estompe le ghost au fil des réussites.
// À placer sur GhostAvatar, avec GestureGhost.
[DefaultExecutionOrder(-90)]   // avant l'AvatarBodyDriver du ghost, qui lit les proxys dans son Update
[RequireComponent(typeof(GestureGhost))]
public class GesturePlayer : MonoBehaviour
{
    static readonly int GripLeftId = Animator.StringToHash("GripL");
    static readonly int GripRightId = Animator.StringToHash("GripR");

    [SerializeField] GestureClip clip;

    [Header("Joueur")]
    [SerializeField] Transform playerHead;        // Main Camera
    [SerializeField] Transform playerLeft;        // contrôleurs : mesure de l'écart
    [SerializeField] Transform playerRight;
    [SerializeField] Transform floor;             // XR Origin
    [Tooltip("PlayerAvatar : le ghost prend son échelle calibrée.")]
    [SerializeField] Transform playerAvatar;

    [Header("Ghost")]
    [SerializeField] Transform ghostHead;         // proxys lus par l'AvatarBodyDriver du ghost
    [SerializeField] Transform ghostLeft;
    [SerializeField] Transform ghostRight;

    [Header("Didacticiel")]
    [Tooltip("Vitesse de lecture : 0,5 pour une démonstration au ralenti.")]
    [SerializeField, Range(0.25f, 1f)] float speed = 1f;
    [SerializeField] float fadeTime = 0.25f;      // s de geste, à l'apparition et à la disparition

    [Header("Option : didacticiel adaptatif")]
    [Tooltip("Mesure l'écart entre les mains du joueur et celles du ghost, et estompe le ghost au fil des réussites.")]
    [SerializeField] bool adaptiveGuidance = false;
    [Tooltip("Visibilité maximale du ghost : baisse après une réussite, remonte après un échec.")]
    [SerializeField, Range(0f, 1f)] float guidance = 1f;
    [SerializeField] float guidanceStep = 0.25f;
    [Tooltip("Écart moyen entre les mains du joueur et celles du ghost en dessous duquel l'essai est réussi (m).")]
    [SerializeField] float successThreshold = 0.10f;
    [Tooltip("Lecture seule : écart moyen du dernier essai (m).")]
    [SerializeField] float lastMeanError;

    GestureGhost ghost;
    Animator ghostAnimator;
    RigBuilder ghostRig;
    AvatarBodyDriver ghostBody;
    bool playing;
    float time;                    // temps du geste (s)
    float scale;                   // hauteur des yeux du joueur / hauteur des yeux enregistrée
    Vector3 anchorOrigin;          // repère d'ancrage : au sol sous la tête du joueur…
    Quaternion anchorRotation;     // … orienté selon son regard, au lancement
    float errorSum;
    int errorCount;

    public GestureClip Clip { get => clip; set => clip = value; }
    public bool IsPlaying => playing;

    void Awake()
    {
        ghost = GetComponent<GestureGhost>();
        ghostAnimator = GetComponent<Animator>();
        ghostRig = GetComponent<RigBuilder>();
        ghostBody = GetComponent<AvatarBodyDriver>();
    }

    void Start() => SetRigActive(false);

    void SetRigActive(bool active)
    {
        ghostBody.enabled = active;
        ghostRig.enabled = active;
    }

    [ContextMenu("Jouer le geste")]
    public void Play()
    {
        if (clip == null || clip.frames.Count < 2)
        {
            Debug.LogWarning("Aucun geste à rejouer : enregistrez-en un ou assignez un GestureClip.");
            return;
        }
        anchorOrigin = playerHead.position;
        anchorOrigin.y = floor.position.y;
        anchorRotation = Quaternion.Euler(0f, AvatarBodyDriver.HeadYaw(playerHead), 0f);
        scale = (playerHead.position.y - floor.position.y) / clip.eyeHeight;
        if (playerAvatar != null) transform.localScale = playerAvatar.localScale;

        time = 0f;
        errorSum = 0f;
        errorCount = 0;
        SetRigActive(true);
        playing = true;
        ApplyFrame(clip.Evaluate(0f));
    }

    void Update()
    {
        if (!playing) return;
        time += Time.deltaTime * speed;
        float duration = clip.Duration;
        ApplyFrame(clip.Evaluate(time));

        // Fondu à l'apparition et à la disparition ; en option, plafonné par le niveau de guidage.
        float fade = Mathf.Min(1f, Mathf.Min(time, duration - time) / Mathf.Max(fadeTime, 0.01f));
        float maxVisibility = adaptiveGuidance ? guidance : 1f;
        ghost.SetGhostVisibility(maxVisibility * Mathf.Clamp01(fade));

        if (adaptiveGuidance)
        {
            // Écart entre les contrôleurs du joueur et les mains du ghost.
            errorSum += 0.5f * (Vector3.Distance(playerLeft.position, ghostLeft.position)
                              + Vector3.Distance(playerRight.position, ghostRight.position));
            errorCount++;
        }

        if (time >= duration) Finish();
    }

    void ApplyFrame(GestureFrame f)
    {
        Place(ghostHead, f.head);
        Place(ghostLeft, f.left);
        Place(ghostRight, f.right);
        if (ghostAnimator != null)
        {
            ghostAnimator.SetFloat(GripLeftId, f.gripLeft);
            ghostAnimator.SetFloat(GripRightId, f.gripRight);
        }
    }

    // Pose du geste → pose dans le monde, ancrée sur le joueur et mise à son échelle.
    void Place(Transform proxy, GesturePose p)
    {
        proxy.SetPositionAndRotation(
            anchorOrigin + anchorRotation * (p.position * scale),
            anchorRotation * p.rotation);
    }

    void Finish()
    {
        playing = false;
        SetRigActive(false);
        ghost.SetGhostVisibility(0f);
        if (!adaptiveGuidance) return;

        lastMeanError = errorCount > 0 ? errorSum / errorCount : 0f;
        bool success = lastMeanError < successThreshold;
        // Estompage du guidage : moins de ghost après une réussite, davantage après un échec.
        guidance = Mathf.Clamp01(guidance + (success ? -guidanceStep : guidanceStep));
        Debug.Log($"Geste : écart moyen {100f * lastMeanError:0.0} cm, {(success ? "réussi" : "à reprendre")}. " +
                  $"Visibilité du ghost au prochain essai : {guidance:0.00}.");
    }
}
