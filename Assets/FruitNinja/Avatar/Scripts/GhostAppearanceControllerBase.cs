// GhostAppearanceControllerBase de Thibault Harquin, corrigé en séance 3 (fourni tel quel en Part 4)
// Modifications :
//  1. Le MaterialPropertyBlock est créé par la classe de base (Awake + garde dans SetGhostVisibility) :
//     une sous-classe ne peut plus l'oublier.
//  2. À visibilité nulle, les renderers sont désactivés : les deux passes ne s'exécutent plus et
//     la prépasse n'écrit plus la profondeur (sinon les jus et explosions transparents situés
//     derrière le ghost invisible disparaissent).
//  3. Option de temps non affecté par Time.timeScale, pour une démonstration pendant une pause.
// Le MaterialPropertyBlock exclut ces renderers du SRP Batcher : acceptable pour un seul ghost
// (quelques draw calls), à vérifier au Frame Debugger.
using System.Collections;
using UnityEngine;

public abstract class GhostAppearanceControllerBase : MonoBehaviour
{
    [SerializeField] protected Shader _ghostShader;
    [SerializeField] private bool _useUnscaledTime = true;

    private static readonly int GhostVisibilityId =
        Shader.PropertyToID("_GhostVisibility");

    private const float HiddenThreshold = 0.001f;

    private Coroutine _visibilityCoroutine;
    protected Renderer[] _ghostRenderers;
    protected MaterialPropertyBlock _propertyBlock;

    // Si une sous-classe déclare son propre Awake, elle doit appeler base.Awake().
    protected virtual void Awake()
    {
        _propertyBlock ??= new MaterialPropertyBlock();
    }

    public void SetGhostVisibility(float visibility)
    {
        visibility = Mathf.Clamp01(visibility);

        if (_ghostRenderers == null)
        {
            return;
        }

        _propertyBlock ??= new MaterialPropertyBlock();
        bool visible = visibility > HiddenThreshold;

        foreach (Renderer renderer in _ghostRenderers)
        {
            if (renderer == null)
            {
                continue;
            }

            // Ghost invisible : on coupe le rendu plutôt que de dessiner un alpha nul.
            renderer.enabled = visible;
            if (!visible)
            {
                continue;
            }

            renderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetFloat(GhostVisibilityId, visibility);
            renderer.SetPropertyBlock(_propertyBlock);
        }
    }

    public void PlayVisibilityPulse(float duration)
    {
        if (_visibilityCoroutine != null)
        {
            StopCoroutine(_visibilityCoroutine);
        }

        _visibilityCoroutine = StartCoroutine(
            VisibilityPulseCoroutine(duration));
    }

    private IEnumerator VisibilityPulseCoroutine(float duration)
    {
        if (duration <= 0f)
        {
            SetGhostVisibility(0f);
            _visibilityCoroutine = null;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            float t = elapsed / duration;
            float visibility = 4f * t * (1f - t);   // 0 -> 1 -> 0
            SetGhostVisibility(visibility);
            elapsed += _useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            yield return null;
        }

        SetGhostVisibility(0f);
        _visibilityCoroutine = null;
    }
}
