using UnityEngine;
using System.Collections;
using UnityEngine.InputSystem;

public class BombController : MonoBehaviour
{
    [Header("Physics")]
    public bool freezeOnExplode = true;

    [Header("Touch Settings")]
    public int touchesToExplode = 3;

    [Header("Shake Settings")]
    public float shakeDuration = 0.8f;
    public float shakeAmplitude = 0.15f;
    public float shakeFrequency = 12f;

    [Header("Explosion Settings")]
    [Tooltip("Quad de flash propre à cette bombe. Vide : quad partagé par toutes les bombes, créé à la première explosion.")]
    public GameObject eclipseQuad;
    [Tooltip("Durée du fade out du flash")]
    public float eclipseFadeOutDuration = 0.5f;

    [Header("Audio - Legacy Fallback")]
    public AudioClip touchSound;
    public AudioClip explosionSound;

    private int hitCount = 0;
    private bool isExploding = false;
    private Vector3 originalPosition;
    private AudioSource audioSource;
    private int generation; // pooling : invalide la séquence d'explosion d'un usage précédent
    private int lastHitFrame = -1;

    // Attentes fixes en cache (une instance par durée, partagée par toutes les bombes).
    private static readonly WaitForSeconds WaitBeforeFlash = new WaitForSeconds(0.3f);
    private static readonly WaitForSeconds WaitFlashHold = new WaitForSeconds(0.1f);
    private static readonly WaitForSeconds WaitAfterFlash = new WaitForSeconds(0.05f);
    private static readonly WaitForSeconds WaitBeforeReturn = new WaitForSeconds(0.2f);

    // B8 : un seul quad de flash et un seul matériau pour toutes les bombes (avant : un quad
    // plein écran par bombe poolée). La bombe qui flashe en est propriétaire ; si elle est
    // désactivée pendant le flash (fin de partie, retour au pool), elle le cache dans OnDisable.
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static GameObject sharedFlashQuad;
    private static Material flashMat;
    private static GameObject activeFlash;
    private static BombController flashOwner;
    private static int liveBombs;

    public System.Action OnBombExploded;

    void Awake()
    {
        liveBombs++;
    }

    void Start()
    {
        originalPosition = transform.position;
        audioSource = GetComponent<AudioSource>();
        if (eclipseQuad != null) eclipseQuad.SetActive(false);
    }

    // Pooling (Part 2, Task 1) : réinitialisation complète des données de jeu à la réactivation
    // (compteur de touches, état d'explosion). La physique est remise à zéro par le pool.
    void OnEnable()
    {
        generation++;
        hitCount = 0;
        isExploding = false;
        lastHitFrame = -1;
    }

    void OnDisable()
    {
        generation++;
        StopAllCoroutines();
        if (flashOwner == this) HideFlash();
    }

    void Update()
    {
        // DEBUG (facultatif) : espace = toucher
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) OnTouch();

    }

    public void OnTouch()
    {
        if (isExploding || lastHitFrame == Time.frameCount) return;
        lastHitFrame = Time.frameCount;
        hitCount++;

        // Son de touche de bombe
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayBombTouch();
        }
        else // Fallback à l'ancien système
        {
            if (touchSound && audioSource)
                audioSource.PlayOneShot(touchSound);
        }

        // Feedback visuel de la pénalité (Part 1, Task 3) : petite explosion à chaque touche,
        // explosion complète au moment où la bombe explose.
        if (hitCount < touchesToExplode && GameFX.Instance != null)
        {
            GameFX.Instance.PlayBombExplosion(transform.position, GameFX.Instance.bombTouchScale);
        }

        if (hitCount >= touchesToExplode)
        {
            FreezePhysicsOnExplode();
            StartExplosionSequence();
        }

        GameManager.Instance?.OnBombTouched();
    }

    private void FreezePhysicsOnExplode()
    {
        if (!freezeOnExplode) return;

        if (!TryGetComponent(out Rigidbody rb))
        {
            Debug.LogWarning("[Bomb] Pas de Rigidbody sur la bombe, rien à figer.", this);
            return;
        }

        Vector3 currentPosition = transform.position;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;
        rb.constraints = RigidbodyConstraints.FreezeAll;

        transform.position = currentPosition;
    }

    private void StartExplosionSequence()
    {
        if (isExploding) return; // une bombe = une seule séquence d'explosion
        isExploding = true;
        originalPosition = transform.position;

        OnBombExploded?.Invoke();

        FreezePhysicsOnExplode();
        StartCoroutine(ExplosionCoroutine());
    }

    private IEnumerator ExplosionCoroutine()
    {
        int gen = generation;
        yield return ShakeCoroutine();          // 1) shake
        yield return FlashCoroutineFinal();     // 2) flash blanc
        yield return WaitBeforeReturn;
        if (gen != generation) yield break;

        if (TryGetComponent(out PooledObject pooled))
            pooled.ReturnToPool();
        else
            ResetBomb();
    }

    private IEnumerator ShakeCoroutine()
    {
        float elapsed = 0f;
        while (elapsed < shakeDuration)
        {
            elapsed += Time.deltaTime;

            float x = Mathf.PerlinNoise(Time.time * shakeFrequency, 0) * 2 - 1;
            float y = Mathf.PerlinNoise(0, Time.time * shakeFrequency) * 2 - 1;
            float z = Mathf.PerlinNoise(Time.time * shakeFrequency, Time.time * shakeFrequency) * 2 - 1;

            transform.position = originalPosition + new Vector3(x, y, z) * shakeAmplitude;
            yield return null;
        }
        transform.position = originalPosition;
    }

    // -------------------- FLASH BLANC --------------------
    private IEnumerator FlashCoroutineFinal()
    {
        if (GameFX.Instance != null) GameFX.Instance.PlayBombExplosion(transform.position);

        // Son d'explosion
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayBombExplosion();
        }
        else // Fallback
        {
            if (explosionSound != null && audioSource != null)
                audioSource.PlayOneShot(explosionSound);
        }

        yield return WaitBeforeFlash;

        GameObject quad = PrepareFlash();
        if (quad != null)
        {
            // Une seule bombe flashe à la fois : la dernière explosion reprend le quad.
            if (flashOwner != null && activeFlash != quad) HideFlash();
            flashOwner = this;
            activeFlash = quad;

            // 1) Apparition instantanée : blanc opaque, court maintien pour l'effet "bang"
            quad.SetActive(true);
            SetFlashAlpha(1f);
            yield return WaitFlashHold;

            // 2) Fade out → 0 (interrompu si une autre bombe a repris le flash)
            float fadeOut = Mathf.Max(0.01f, eclipseFadeOutDuration);
            for (float t = 0f; t < fadeOut && flashOwner == this; t += Time.deltaTime)
            {
                SetFlashAlpha(Mathf.Lerp(1f, 0f, t / fadeOut));
                yield return null;
            }
            if (flashOwner == this) HideFlash();
        }

        yield return WaitAfterFlash;
    }

    // Quad (celui de la bombe, sinon le quad partagé) parenté à la caméra, avec le matériau
    // de flash partagé. Null si aucune caméra ou aucun shader utilisable.
    private GameObject PrepareFlash()
    {
        Camera cam = FindFlashCamera();
        if (cam == null)
        {
            Debug.LogWarning("[Bomb] Aucune caméra trouvée pour le flash.", this);
            return null;
        }
        if (!EnsureFlashMaterial()) return null;

        GameObject quad = eclipseQuad;
        if (quad == null)
        {
            if (sharedFlashQuad == null) sharedFlashQuad = CreateFlashQuad();
            quad = sharedFlashQuad;
        }

        quad.transform.SetParent(cam.transform, worldPositionStays: false);
        quad.transform.localPosition = new Vector3(0f, 0f, 0.3f);
        quad.transform.localRotation = Quaternion.identity;
        quad.transform.localScale = new Vector3(2f, 2f, 1f);

        if (!quad.TryGetComponent(out MeshRenderer flashRenderer))
        {
            Debug.LogError("[Bomb] Le quad de flash n'a pas de MeshRenderer.", this);
            return null;
        }
        flashRenderer.sharedMaterial = flashMat;
        return quad;
    }

    private static Camera FindFlashCamera()
    {
        Camera cam = Camera.main;
        if (cam != null) return cam;
        foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            if (c.isActiveAndEnabled) return c;
        return null;
    }

    // Quad sans collider (avant : CreatePrimitive puis DestroyImmediate du collider en jeu).
    private static GameObject CreateFlashQuad()
    {
        var quad = new GameObject("DynamicFlashQuad");
        quad.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        quad.AddComponent<MeshRenderer>();
        quad.SetActive(false);
        return quad;
    }

    private static bool EnsureFlashMaterial()
    {
        if (flashMat != null) return true;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit"); // URP
        if (shader == null) shader = Shader.Find("Unlit/Transparent");  // Built-in transparent
        if (shader == null) shader = Shader.Find("Unlit/Color");        // Built-in
        if (shader == null) shader = Shader.Find("Standard");           // fallback
        if (shader == null)
        {
            Debug.LogError("[Bomb] No suitable shader found for flash!");
            return false;
        }

        flashMat = new Material(shader) { name = "BombFlash" };

        // Configuration blending/transparence
        flashMat.SetOverrideTag("RenderType", "Transparent");
        flashMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        flashMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        flashMat.DisableKeyword("_ALPHATEST_ON");
        flashMat.EnableKeyword("_ALPHABLEND_ON");
        flashMat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        flashMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        // URP : Transparent + Alpha
        if (flashMat.HasProperty("_Surface")) flashMat.SetFloat("_Surface", 1f);
        if (flashMat.HasProperty("_Blend"))   flashMat.SetFloat("_Blend", 0f);
        if (flashMat.HasProperty("_QueueControl")) flashMat.SetFloat("_QueueControl", 1f);

        // Affichage "au-dessus de tout" si dispo
        if (flashMat.HasProperty("_ZWrite")) flashMat.SetInt("_ZWrite", 0);
        if (flashMat.HasProperty("_ZTest"))  flashMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);

        // Couleur BLANCHE (alpha 0 au repos)
        SetFlashAlpha(0f);
        return true;
    }

    // Blanc, alpha variable (gère _BaseColor en URP ou _Color en Built-in).
    private static void SetFlashAlpha(float a)
    {
        if (flashMat == null) return;
        var c = new Color(1f, 1f, 1f, a);
        if (flashMat.HasProperty(BaseColorId)) flashMat.SetColor(BaseColorId, c);
        else if (flashMat.HasProperty(ColorId)) flashMat.SetColor(ColorId, c);
    }

    private static void HideFlash()
    {
        SetFlashAlpha(0f);
        if (activeFlash != null) activeFlash.SetActive(false);
        activeFlash = null;
        flashOwner = null;
    }

    private void ResetBomb()
    {
        hitCount = 0;
        isExploding = false;
    }

    // Méthode pour forcer l'explosion (utile pour le debug)
    public void ForceExplode()
    {
        if (!isExploding)
        {
            hitCount = touchesToExplode;
            FreezePhysicsOnExplode();
            StartExplosionSequence();
        }
    }

    // Nettoyage FINAL (déchargement de scène, pas à chaque retour au pool) : le quad partagé
    // est parenté à la caméra, hors des bombes ; il part avec la dernière bombe détruite.
    void OnDestroy()
    {
        if (--liveBombs > 0) return;
        if (sharedFlashQuad != null) Destroy(sharedFlashQuad);
        if (flashMat != null) Destroy(flashMat);
        sharedFlashQuad = null;
        flashMat = null;
        activeFlash = null;
        flashOwner = null;
    }
}
