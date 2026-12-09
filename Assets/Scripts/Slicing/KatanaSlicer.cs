using UnityEngine;
using System.Collections.Generic;

public class KatanaSlicer : MonoBehaviour
{
    // Ghost Run : coupe du joueur (fruit, point et normale du plan), enregistrée dans le journal de manche.
    public static event System.Action<GameObject, Vector3, Vector3> FruitSliced;

    [Header("Slicing Settings")]
    public float minSliceVelocity = 0.5f; // RÉDUIT de 2.0 à 0.5
    public LayerMask fruitLayer = 1;
    public float sliceCooldown = 0.1f; // AJOUT: Cooldown entre les slices

    [Header("Audio")]
    public bool enableSwipeSounds = true;
    public float minSwipeSpeedForSound = 1.0f;
    
    [Header("Debug")]
    public bool showDebugGizmos = true;
    
    private Slicer slicer;
    private Vector3[] velocityBuffer = new Vector3[10];
    private int bufferIndex = 0;
    private Vector3 lastPosition;
    private float currentSpeed;
    
    // AJOUT: Système anti-découpe multiple
    private HashSet<GameObject> slicedThisFrame = new HashSet<GameObject>();
    private float lastSliceTime;
    private bool wasSwiping;
    
    void Start()
    {
        slicer = FindAnyObjectByType<Slicer>();
        if (slicer == null)
            Debug.LogError("No Slicer found in scene! Add a Slicer component to a GameObject.");
        
        lastPosition = transform.position;
        
        for (int i = 0; i < velocityBuffer.Length; i++)
        {
            velocityBuffer[i] = Vector3.zero;
        }
    }

    void Update()
    {
        Vector3 currentVelocity = CalculateInstantVelocity();
        velocityBuffer[bufferIndex] = currentVelocity;
        bufferIndex = (bufferIndex + 1) % velocityBuffer.Length;
        
        currentSpeed = currentVelocity.magnitude;
        
        // B4 : un whoosh au début de chaque geste rapide (front montant), pas un par frame.
        // AudioManager ajoute un délai minimal entre deux whoosh, partagé par les deux sabres.
        bool swiping = enableSwipeSounds && currentSpeed > minSwipeSpeedForSound;
        if (swiping && !wasSwiping) PlaySwipeSound();
        wasSwiping = swiping;
        
        // AJOUT: Réinitialiser la liste des fruits coupés à chaque frame
        if (slicedThisFrame.Count > 0)
        {
            slicedThisFrame.Clear();
        }
        
        lastPosition = transform.position;
    }

    void OnTriggerEnter(Collider other)
    {
        if (slicer == null) return;
        
        // Temps réel : le sabre suit la main, même pendant le bullet-time (A4).
        if (Time.unscaledTime - lastSliceTime < sliceCooldown) return;

        // Détection des FRUITS
        if (IsSliceableFruit(other.gameObject))
        {
            TrySliceFruit(other.gameObject);
        }
        // Détection des BOMBES
        else if (IsBomb(other.gameObject))
        {
            TryTouchBomb(other.gameObject);
        }
    }

    private bool IsBomb(GameObject obj)
    {
        if (obj == null) return false;
        
        // Méthode 1: Vérifier par le tag (RECOMMANDÉE)
        if (obj.CompareTag("Bomb")) 
            return true;
        
        // Méthode 2: Vérifier par le composant (TryGetComponent : pas d'allocation si absent)
        return obj.TryGetComponent(out BombController _);
    }

    private void TryTouchBomb(GameObject bombObject)
    {
        Vector3 averageVelocity = CalculateAverageVelocity();
        float speed = averageVelocity.magnitude;
        
        if (speed > minSliceVelocity)
        {
            // OnTouch joue déjà le son de touche (évite le son en double).
            if (bombObject.TryGetComponent(out BombController bomb)) bomb.OnTouch();
        }
    }

    private bool IsSliceableFruit(GameObject obj)
    {
        if (fruitLayer != 0 && ((1 << obj.layer) & fruitLayer) == 0)
            return false;
            
        // Composants plutôt que obj.name : lire le nom alloue une chaîne à chaque contact.
        bool hasMesh = obj.TryGetComponent(out MeshFilter _);
        bool isNotSlice = !obj.TryGetComponent(out SlicedPiece _);
        bool isNotKatana = !obj.CompareTag("Katana");

        return hasMesh && isNotSlice && isNotKatana;
    }

    private void TrySliceFruit(GameObject fruit)
    {
        // AJOUT: Empêcher la découpe multiple du même fruit
        if (slicedThisFrame.Contains(fruit)) return;
        
        Vector3 averageVelocity = CalculateAverageVelocity();
        float speed = averageVelocity.magnitude;
        
        if (speed > minSliceVelocity)
        {
            Vector3 slicePoint = GetSlicePoint(fruit);
            Vector3 sliceNormal = CalculateSliceNormal(averageVelocity);
            FruitController fruitController = fruit.GetComponentInParent<FruitController>();

            // Pooling (Part 2, Task 1) : garde « un fruit = un score » partagée par les DEUX
            // sabres (le HashSet local ne couvre que ce sabre, et seulement cette frame).
            if (fruitController != null && !fruitController.TryMarkSliced()) return;

            FruitSliced?.Invoke(fruit, slicePoint, sliceNormal);   // avant la coupe : le fruit est encore en place
            slicer.Slice(fruit, slicePoint, sliceNormal);

            // Effet de jus au point de contact (Part 1, Task 3)
            if (GameFX.Instance != null)
            {
                GameFX.Instance.PlayFruitJuice(slicePoint, fruitController != null ? fruitController.juiceColor : Color.yellow);
            }
            // AJOUT: Marquer le fruit comme déjà coupé
            slicedThisFrame.Add(fruit);
            lastSliceTime = Time.unscaledTime;
            
            // NOUVEAU : Notifier le GameManager
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnFruitSliced(fruit);
            }
            
            // Son de découpe de fruit
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayFruitSlice();
            }
        }
    }

    private void PlaySwipeSound()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayKatanaWhoosh();
        }
    }

    private Vector3 GetSlicePoint(GameObject fruit)
    {
        Collider fruitCollider = fruit.GetComponent<Collider>();
        if (fruitCollider != null)
        {
            return fruitCollider.ClosestPoint(transform.position);
        }
        return fruit.transform.position;
    }

    private Vector3 CalculateSliceNormal(Vector3 velocity)
    {
        Vector3 bladeDirection = transform.forward;
        Vector3 sliceNormal = Vector3.Cross(velocity.normalized, bladeDirection).normalized;
        
        if (sliceNormal.sqrMagnitude < 0.1f)
        {
            sliceNormal = transform.right;
        }
        
        return sliceNormal;
    }

    private Vector3 CalculateInstantVelocity()
    {
        // Temps réel : la vitesse du sabre reste physique même si Time.timeScale change
        // (avec deltaTime, un ralenti à 0,3 gonflait la vitesse d'un facteur 3,3). Pas de capture
        // s'il existe (banc, captures de démo), comme le bullet-time.
        float dt = BulletTime.RealDeltaTime;
        if (dt < 0.0001f) return Vector3.zero;
        return (transform.position - lastPosition) / dt;
    }

    private Vector3 CalculateAverageVelocity()
    {
        Vector3 sum = Vector3.zero;
        int count = 0;
        
        for (int i = 0; i < velocityBuffer.Length; i++)
        {
            if (velocityBuffer[i] != Vector3.zero)
            {
                sum += velocityBuffer[i];
                count++;
            }
        }
        
        return count > 0 ? sum / count : Vector3.zero;
    }
    
    void OnDrawGizmos()
    {
        if (!showDebugGizmos || !Application.isPlaying) return;
        
        Vector3 averageVelocity = CalculateAverageVelocity();
        float speed = averageVelocity.magnitude;
        
        Gizmos.color = speed > minSliceVelocity ? Color.green : Color.red;
        Gizmos.DrawRay(transform.position, averageVelocity.normalized * 0.3f);
        
        Gizmos.color = speed > minSliceVelocity ? new Color(0, 1, 0, 0.3f) : new Color(1, 0, 0, 0.3f);
        Gizmos.DrawWireSphere(transform.position, speed * 0.1f);
        
        if (speed > 0.1f)
        {
            Vector3 sliceNormal = CalculateSliceNormal(averageVelocity);
            Gizmos.color = Color.cyan;
            Gizmos.DrawRay(transform.position, sliceNormal * 0.2f);
        }
        
        Gizmos.color = Color.blue;
        Gizmos.DrawRay(transform.position, transform.forward * 0.2f);
    }
}