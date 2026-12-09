using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Animations.Rigging;

// Rival du Ghost Run : second avatar fantôme (distinct du ghost tutoriel de la Part 4) qui rejoue les
// poses d'un journal de manche, à côté du joueur. Les poses sont appliquées à chaque image dans Update,
// jamais en coroutine. Hors lecture, le rival ne coûte rien : renderers, rig et AvatarBodyDriver
// coupés, Animator en Cull Completely.
[DefaultExecutionOrder(-90)]   // avant l'AvatarBodyDriver du rival, qui lit les proxys dans son Update
[RequireComponent(typeof(GestureGhost))]
public class GhostRunRival : MonoBehaviour
{
    static readonly int GripLeftId = Animator.StringToHash("GripL");
    static readonly int GripRightId = Animator.StringToHash("GripR");
    static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("GhostRun.Rival");   // mesure (fiche E4)

    [Header("Proxys lus par l'AvatarBodyDriver du rival")]
    [SerializeField] Transform proxyHead;
    [SerializeField] Transform proxyLeft;
    [SerializeField] Transform proxyRight;

    [Header("Apparence")]
    [Tooltip("Place du rival dans le repère du joueur au départ de la manche (m).")]
    [SerializeField] Vector3 offset = new Vector3(1.1f, 0f, -0.2f);
    [Tooltip("Liseré de dissolution des morceaux coupés par le rival.")]
    [SerializeField] Color edgeColor = new Color(0.75f, 0.3f, 1f);
    [Tooltip("Matériau fantôme du rival, repris par ses lames.")]
    [SerializeField] Material bladeMaterial;
    [SerializeField] TMP_Text scoreText;
    [SerializeField] float fadeTime = 0.5f;

    GestureGhost ghost;
    Animator ghostAnimator;
    RigBuilder ghostRig;
    AvatarBodyDriver ghostBody;
    Renderer[] blades;

    GhostRunClip clip;
    bool playing;
    int cursor;
    float start;
    float scale;
    Vector3 anchorOrigin;
    Quaternion anchorRotation;

    public Color EdgeColor => edgeColor;

    void Awake()
    {
        ghost = GetComponent<GestureGhost>();
        ghostAnimator = GetComponent<Animator>();
        ghostRig = GetComponent<RigBuilder>();
        ghostBody = GetComponent<AvatarBodyDriver>();
    }

    void Start()
    {
        SetActive(false);
        ghost.SetGhostVisibility(0f);
    }

    // Lance la lecture du journal, ancrée sur la position et le regard du joueur.
    public void Play(GhostRunClip runClip, Transform playerHead, Transform floor, Transform playerAvatar,
                     Transform leftController, Transform rightController)
    {
        clip = runClip;
        anchorRotation = Quaternion.Euler(0f, AvatarBodyDriver.HeadYaw(playerHead), 0f);
        anchorOrigin = playerHead.position;
        anchorOrigin.y = floor.position.y;
        anchorOrigin += anchorRotation * offset;
        scale = (playerHead.position.y - floor.position.y) / clip.eyeHeight;
        if (playerAvatar != null) transform.localScale = playerAvatar.localScale;
        if (blades == null) blades = CreateBlades(leftController, rightController);

        if (scoreText != null)
        {
            var textPosition = anchorOrigin + Vector3.up * 1.95f * scale;
            scoreText.transform.SetPositionAndRotation(textPosition, Quaternion.LookRotation(textPosition - playerHead.position));
            ShowScore(0);
        }
        cursor = 0;
        start = Time.time;
        playing = true;
        SetActive(true);
        ApplyFrame(clip.EvaluateFrom(ref cursor, 0f));
    }

    public void Stop()
    {
        if (!playing) return;
        playing = false;
        SetActive(false);
        ghost.SetGhostVisibility(0f);
    }

    public void ShowScore(int score)
    {
        if (scoreText != null) scoreText.SetText("Rival {0:0}", score);
    }

    void Update()
    {
        if (!playing) return;
        using var _ = UpdateMarker.Auto();
        float t = Time.time - start;
        ApplyFrame(clip.EvaluateFrom(ref cursor, t));
        // Fondu d'apparition ; ensuite la visibilité reste à 1, sans réécrire les MaterialPropertyBlock.
        if (t <= fadeTime + Time.deltaTime) ghost.SetGhostVisibility(Mathf.Clamp01(t / Mathf.Max(fadeTime, 0.01f)));
    }

    void SetActive(bool active)
    {
        ghostBody.enabled = active;
        ghostRig.enabled = active;
        if (blades != null) foreach (var blade in blades) blade.enabled = active;
        if (scoreText != null) scoreText.gameObject.SetActive(active);
    }

    void ApplyFrame(GestureFrame f)
    {
        Place(proxyHead, f.head);
        Place(proxyLeft, f.left);
        Place(proxyRight, f.right);
        ghostAnimator.SetFloat(GripLeftId, f.gripLeft);
        ghostAnimator.SetFloat(GripRightId, f.gripRight);
    }

    void Place(Transform proxy, GesturePose p) =>
        proxy.SetPositionAndRotation(anchorOrigin + anchorRotation * (p.position * scale), anchorRotation * p.rotation);

    // Lames visuelles du rival : copie du maillage des sabres du joueur (variante de la plateforme
    // déjà appliquée), sans collider ni KatanaSlicer : les coupes du rival sont des événements.
    Renderer[] CreateBlades(Transform leftController, Transform rightController)
    {
        var katanas = FindObjectsByType<KatanaSlicer>(FindObjectsSortMode.None);
        var result = new System.Collections.Generic.List<Renderer>();
        foreach (var katana in katanas)
        {
            bool left = katana.transform.IsChildOf(leftController);
            if (!left && !katana.transform.IsChildOf(rightController)) continue;
            if (!katana.TryGetComponent(out MeshFilter source)) continue;
            Transform controller = left ? leftController : rightController;
            var blade = new GameObject(left ? "RivalBlade_L" : "RivalBlade_R");
            blade.transform.SetParent(left ? proxyLeft : proxyRight, false);
            blade.transform.localPosition = controller.InverseTransformPoint(katana.transform.position);
            blade.transform.localRotation = Quaternion.Inverse(controller.rotation) * katana.transform.rotation;
            blade.transform.localScale = katana.transform.lossyScale;
            blade.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            var renderer = blade.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = bladeMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            result.Add(renderer);
        }
        return result.ToArray();
    }
}
