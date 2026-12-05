using UnityEngine;
using UnityEngine.InputSystem;

// Transmet à l'Animator de l'avatar la pression des gâchettes de préhension.
[RequireComponent(typeof(Animator))]
public class AvatarAnimatorParameters : MonoBehaviour
{
    // Mêmes noms que les paramètres de l'Animator Controller
    static readonly int GripLeftId = Animator.StringToHash("GripL");
    static readonly int GripRightId = Animator.StringToHash("GripR");

    [SerializeField] InputActionReference leftGrip;   // XRI Left Interaction/Select Value
    [SerializeField] InputActionReference rightGrip;  // XRI Right Interaction/Select Value
    [Tooltip("Fermeture de la main au repos : 0 si le sabre se saisit avec la gâchette, environ 0,5 s'il reste attaché.")]
    [SerializeField, Range(0f, 1f)] float minClosure = 0f;
    [Tooltip("Amortissement du paramètre (s). Trop long : la main réagit en retard.")]
    [SerializeField] float dampTime = 0.04f;

    Animator animator;

    void Awake() => animator = GetComponent<Animator>();

    void OnEnable()
    {
        // Sans effet si l'Input Action Manager du XR Origin a déjà activé les actions.
        if (leftGrip != null) leftGrip.action.Enable();
        if (rightGrip != null) rightGrip.action.Enable();
    }

    void Update()
    {
        animator.SetFloat(GripLeftId, Closure(leftGrip), dampTime, Time.deltaTime);
        animator.SetFloat(GripRightId, Closure(rightGrip), dampTime, Time.deltaTime);
    }

    float Closure(InputActionReference grip)
    {
        float pressed = grip != null ? grip.action.ReadValue<float>() : 0f;
        return Mathf.Lerp(minClosure, 1f, pressed);
    }
}
