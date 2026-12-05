using UnityEngine;

// Apparence du ghost du geste : sous-classe du contrôleur de Thibault Harquin (corrigé en séance 3).
// Récupère les renderers de l'avatar fantôme, le rend invisible au départ et masque sa tête,
// qui passerait devant les yeux du joueur quand le ghost lui est superposé.
public class GestureGhost : GhostAppearanceControllerBase
{
    [Tooltip("Masque la tête du ghost : superposé au joueur, elle passerait devant ses yeux.")]
    [SerializeField] bool hideHead = true;

    Transform headBone;

    protected override void Awake()
    {
        base.Awake();
        _ghostRenderers = GetComponentsInChildren<Renderer>(true);
        Animator animator = GetComponent<Animator>();
        if (animator != null && animator.isHuman)
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
    }

    // Invisible au départ : renderers coupés, donc ni passe de rendu ni (en Cull Completely) animation.
    void Start() => SetGhostVisibility(0f);

    void LateUpdate()
    {
        // Après l'Animator et le rig, avant le rendu.
        if (hideHead && headBone != null) headBone.localScale = Vector3.one * 0.001f;
    }
}
