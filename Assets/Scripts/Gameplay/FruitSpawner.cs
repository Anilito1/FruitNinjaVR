using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class FruitSpawner : MonoBehaviour
{
    [Header("Fruit Settings")]
    public GameObject[] fruitPrefabs;
    public Transform[] spawnPoints;

    [Header("Bomb Settings")] 
    [Range(0f, 1f)]
    public float bombSpawnChance = 0.1f;
    public int bombPrefabIndex = 8;

    [Header("Bonus Settings")]
    [Tooltip("Fruit bonus (Part 1) : rare, rapporte plus de points.")]
    public GameObject bonusFruitPrefab;
    [Range(0f, 1f)]
    public float bonusSpawnChance = 0.07f;

    [Header("Spawn Settings")]
    public float minSpawnInterval = 0.5f;
    public float maxSpawnInterval = 1.5f;
    public float minForce = 10f;
    public float maxForce = 15f;
    public float destroyYLevel = -2f;
    
    [Header("Game Physics")]
    public float gravityScale = 0.8f;
    public float fruitLinearDamping = 0.1f;
    public float fruitAngularDamping = 0.05f;

    [Header("Rotation Settings")]
    [Range(0f, 50f)]
    public float maxRotationStrength = 20f; 
    public bool randomizeRotationAxis = true;

    [Header("Spawn Patterns")]
    public int[] simultaneousSpawnCounts = { 1, 2, 3 };
    public float[] patternProbabilities = { 0.4f, 0.4f, 0.2f };
    public float simultaneousSpawnDelay = 0.1f;

    private Dictionary<int, List<GameObject>> activeFruitsByLine = new Dictionary<int, List<GameObject>>();
    // Instant où chaque point de spawn redevient libre (remplace une coroutine par fruit).
    private float[] spawnPointBusyUntil;
    private Coroutine spawnCoroutine;

    // Chemins chauds (L3) : attentes fixes en cache, listes réutilisées, pas de new par spawn.
    private static readonly WaitForSeconds StartDelay = new WaitForSeconds(2f);
    private static readonly WaitForSeconds PreSpawnDelay = new WaitForSeconds(0.05f);
    private WaitForSeconds betweenSimultaneousSpawns;
    private readonly List<int> freePoints = new List<int>();
    private readonly List<int> fruitIndices = new List<int>();

    // Gravité réduite des fruits en jeu, appliquée dans FixedUpdate (C5 d7 : la physique
    // ne passe pas par une coroutine). Une entrée vaut pour un usage de l'instance poolée :
    // rendue au pool ou ressortie, elle ne reçoit plus la force de l'usage précédent.
    private struct FallingFruit
    {
        public Rigidbody body;
        public PooledObject pooled;
        public int use;
    }
    private readonly List<FallingFruit> falling = new List<FallingFruit>();

    // B7 : générateur propre au spawner. Le Random global d'Unity est aussi tiré par le Slicer
    // (couple des morceaux) à chaque coupe : la vague dépendait donc des coupes. Avec SetSeed,
    // BenchMode rejoue la même vague quelle que soit la version du jeu mesurée.
    private System.Random rng = new System.Random();

    public void SetSeed(int seed) => rng = new System.Random(seed);

    float RandomValue() => (float)rng.NextDouble();
    float RandomRange(float min, float max) => min + (max - min) * RandomValue();
    int RandomRange(int min, int max) => max > min ? rng.Next(min, max) : min;

    // Rotation uniforme (méthode de Shoemake), comme UnityEngine.Random.rotation.
    Quaternion RandomRotation()
    {
        float u1 = RandomValue(), u2 = RandomValue() * 2f * Mathf.PI, u3 = RandomValue() * 2f * Mathf.PI;
        float a = Mathf.Sqrt(1f - u1), b = Mathf.Sqrt(u1);
        return new Quaternion(a * Mathf.Sin(u2), a * Mathf.Cos(u2), b * Mathf.Sin(u3), b * Mathf.Cos(u3));
    }

    void Start()
    {
        InitializeSpawner();
        WarmPools();
        if (PoolManager.Instance != null)
            PoolManager.Instance.Returned += RemoveFruitFromLine;
    }

    // Préchauffe un pool par prefab (fruits ordinaires, bonus, bombes).
    // Les stocks sont justifiés dans PoolManager à partir des mesures « avant ».
    void WarmPools()
    {
        var pm = PoolManager.Instance;
        if (pm == null) return;
        if (fruitPrefabs != null)
            foreach (var prefab in fruitPrefabs)
                if (prefab != null) pm.Warm(prefab, pm.StockFor(prefab));
        if (bonusFruitPrefab != null) pm.Warm(bonusFruitPrefab, pm.StockFor(bonusFruitPrefab));
    }

    // NOUVEAU : Méthode d'initialisation séparée pour le redémarrage
    public void InitializeSpawner()
    {
        betweenSimultaneousSpawns = new WaitForSeconds(simultaneousSpawnDelay);
        fruitIndices.Clear();
        if (fruitPrefabs != null)
            for (int i = 0; i < fruitPrefabs.Length; i++)
                if (i != bombPrefabIndex && fruitPrefabs[i] != null) fruitIndices.Add(i);

        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            spawnPointBusyUntil = new float[spawnPoints.Length];
            InitializeFruitLines();
        }
        else
        {
            Debug.LogError("❌ Aucun spawn point configuré!");
        }
    }

    void OnDestroy()
    {
        if (PoolManager.Instance != null)
            PoolManager.Instance.Returned -= RemoveFruitFromLine;
    }

    void InitializeFruitLines()
    {
        activeFruitsByLine.Clear();
        
        for (int i = 0; i < spawnPoints.Length; i++)
        {
            if (spawnPoints[i] != null)
            {
                int lineKey = GetLineKey(spawnPoints[i].position);
                if (!activeFruitsByLine.ContainsKey(lineKey))
                {
                    activeFruitsByLine[lineKey] = new List<GameObject>();
                }
            }
        }
    }

    int GetLineKey(Vector3 position)
    {
        return Mathf.RoundToInt(position.x / 0.5f);
    }

    Quaternion GetRandomRotation()
    {
        return RandomRotation();
    }

    public void StartSpawnSystem()
    {
        if (spawnCoroutine != null) return;
        var pools = PoolManager.Instance;
        if (pools == null) return;
        pools.ReturnAllActive();
        pools.StartCleanup(destroyYLevel, transform.position);
        spawnCoroutine = StartCoroutine(SpawnLoop());
    }

    IEnumerator SpawnLoop()
    {
        yield return StartDelay;
        while (GameManager.Instance != null && GameManager.Instance.IsGameRunning())
        {
            // Intervalle aléatoire : une attente par frame plutôt qu'un new WaitForSeconds par vague.
            // Temps de jeu (A4) : les vagues font partie du monde ralenti ; à ×0,35 elles arrivent
            // 2,9 fois moins souvent en temps réel, et la pause les arrête.
            float next = Time.time + RandomRange(minSpawnInterval, maxSpawnInterval);
            do yield return null; while (Time.time < next);
            if (!GameManager.Instance.IsGameRunning()) break;
            if (PoolManager.Instance == null || !PoolManager.Instance.CanSpawn) continue;

            int spawnCount = GetRandomSpawnCount();
            if (spawnCount == 1) SpawnSingleFruit();
            else yield return SpawnMultipleFruits(spawnCount);
        }
        spawnCoroutine = null;
    }

    int GetRandomSpawnCount()
    {
        float randomValue = RandomValue();
        float cumulative = 0f;

        for (int i = 0; i < patternProbabilities.Length; i++)
        {
            cumulative += patternProbabilities[i];
            if (randomValue <= cumulative)
                return simultaneousSpawnCounts[i];
        }

        return 1;
    }

    void SpawnSingleFruit()
    {
        int availableSpawnPoint = GetAvailableSpawnPoint();
        if (availableSpawnPoint != -1)
        {
            StartCoroutine(SpawnFruitAtPoint(availableSpawnPoint));
        }
    }

    IEnumerator SpawnMultipleFruits(int count)
    {
        // freePoints n'est rempli que depuis SpawnLoop, qui attend la fin de cette vague.
        if (CollectAvailableSpawnPoints(count) < count) yield break;

        for (int i = 0; i < count; i++)
        {
            if (!PoolManager.Instance.CanSpawn) break;
            StartCoroutine(SpawnFruitAtPoint(freePoints[i]));
            yield return betweenSimultaneousSpawns;
        }
    }

    IEnumerator SpawnFruitAtPoint(int spawnIndex)
    {
        if (spawnIndex < 0 || spawnIndex >= spawnPointBusyUntil.Length) yield break;
        if (fruitPrefabs == null || fruitPrefabs.Length == 0) yield break;
        if (spawnPoints == null || spawnIndex >= spawnPoints.Length || spawnPoints[spawnIndex] == null) yield break;

        spawnPointBusyUntil[spawnIndex] = float.MaxValue;
        yield return PreSpawnDelay;

        if (PoolManager.Instance == null || !PoolManager.Instance.CanSpawn)
        {
            spawnPointBusyUntil[spawnIndex] = 0f;
            yield break;
        }

        GameObject fruitPrefab = ChooseFruitOrBomb();

        if (fruitPrefab == null)
        {
            spawnPointBusyUntil[spawnIndex] = Time.time + 0.1f;
            yield break;
        }

        Transform spawnPoint = spawnPoints[spawnIndex];
        // Pooling (Part 2, Task 1) : réutilisation d'une instance réinitialisée au lieu d'Instantiate.
        GameObject fruit = PoolManager.Instance.Spawn(fruitPrefab, spawnPoint.position, GetRandomRotation());

        if (fruit != null)
        {
            EnsureFruitComponents(fruit);

            int lineKey = GetLineKey(spawnPoint.position);
            if (!activeFruitsByLine.ContainsKey(lineKey))
            {
                activeFruitsByLine[lineKey] = new List<GameObject>();
            }
            activeFruitsByLine[lineKey].Add(fruit);

            SetupFruitPhysics(fruit);
        }

        spawnPointBusyUntil[spawnIndex] = Time.time + 1f;
    }

    // TryGetComponent : pas d'allocation quand le composant manque (GetComponent en alloue une
    // en éditeur). Les instances poolées gardent les composants ajoutés au premier usage.
    void EnsureFruitComponents(GameObject fruit)
    {
        if (fruit == null) return;

        if (!fruit.TryGetComponent(out Rigidbody _))
        {
            Rigidbody rb = fruit.AddComponent<Rigidbody>();
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        if (fruit.TryGetComponent(out FruitController _) || fruit.TryGetComponent(out BombController _)) return;
        if (IsBombByName(fruit)) fruit.AddComponent<BombController>();
        else fruit.AddComponent<FruitController>();
    }

    private GameObject ChooseFruitOrBomb()
    {
        if (ShouldSpawnBomb() && IsBombAvailable())
        {
            return fruitPrefabs[bombPrefabIndex];
        }
        if (bonusFruitPrefab != null && RandomValue() < bonusSpawnChance)
        {
            return bonusFruitPrefab;
        }
        return GetRandomFruit();
    }

    private bool ShouldSpawnBomb()
    {
        return RandomValue() < bombSpawnChance;
    }

    private bool IsBombAvailable()
    {
        return bombPrefabIndex >= 0 &&
               bombPrefabIndex < fruitPrefabs.Length &&
               fruitPrefabs[bombPrefabIndex] != null;
    }

    private GameObject GetRandomFruit()
    {
        if (fruitPrefabs == null || fruitPrefabs.Length == 0) return null;
        if (fruitPrefabs.Length <= 1) return fruitPrefabs[0];

        if (fruitIndices.Count == 0)
        {
            for (int i = 0; i < fruitPrefabs.Length; i++)
            {
                if (fruitPrefabs[i] != null) return fruitPrefabs[i];
            }
            return fruitPrefabs[0];
        }

        return fruitPrefabs[fruitIndices[RandomRange(0, fruitIndices.Count)]];
    }

    private static bool IsBombByName(GameObject obj)
    {
        return obj.name.IndexOf("bomb", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    void SetupFruitPhysics(GameObject fruit)
    {
        if (fruit == null) return;
        if (!fruit.TryGetComponent(out Rigidbody rb)) return;

        rb.linearDamping = fruitLinearDamping;
        rb.angularDamping = fruitAngularDamping;
        rb.useGravity = true;
        rb.mass = RandomRange(0.8f, 1.2f);

        Vector3 forceDirection = Vector3.up;
        float forceMagnitude = RandomRange(minForce, maxForce);

        Vector3 force = forceDirection * forceMagnitude;
        rb.AddForce(force, ForceMode.Impulse);

        Vector3 torque = CalculateTorque();
        rb.AddTorque(torque, ForceMode.Impulse);

        if (fruit.TryGetComponent(out PooledObject pooled))
            falling.Add(new FallingFruit { body = rb, pooled = pooled, use = pooled.UseGeneration });
    }

    Vector3 CalculateTorque()
    {
        if (maxRotationStrength <= 0f)
            return Vector3.zero;

        if (randomizeRotationAxis)
        {
            return new Vector3(
                RandomRange(-maxRotationStrength, maxRotationStrength),
                RandomRange(-maxRotationStrength, maxRotationStrength),
                RandomRange(-maxRotationStrength, maxRotationStrength)
            );
        }
        else
        {
            return new Vector3(
                RandomRange(-maxRotationStrength * 0.2f, maxRotationStrength * 0.2f),
                RandomRange(-maxRotationStrength, maxRotationStrength),
                RandomRange(-maxRotationStrength * 0.2f, maxRotationStrength * 0.2f)
            );
        }
    }

    // Même force que l'ancienne coroutine (un AddForce avant chaque pas physique), pour tous
    // les fruits en une boucle. Les entrées périmées (fruit rendu ou réutilisé) sont retirées.
    void FixedUpdate()
    {
        if (falling.Count == 0) return;
        Vector3 extraGravity = Physics.gravity * (gravityScale - 1f);
        for (int i = falling.Count - 1; i >= 0; i--)
        {
            var f = falling[i];
            if (f.body == null || !f.pooled.InUse || f.pooled.UseGeneration != f.use)
            {
                falling[i] = falling[falling.Count - 1];
                falling.RemoveAt(falling.Count - 1);
                continue;
            }
            if (f.body.useGravity) f.body.AddForce(extraGravity, ForceMode.Acceleration);
        }
    }

    bool IsSpawnPointFree(int i)
    {
        return spawnPoints[i] != null &&
               i < spawnPointBusyUntil.Length &&
               Time.time >= spawnPointBusyUntil[i] &&
               IsLineAvailable(spawnPoints[i].position);
    }

    int GetAvailableSpawnPoint()
    {
        if (spawnPoints == null || spawnPointBusyUntil == null) return -1;

        freePoints.Clear();
        for (int i = 0; i < spawnPoints.Length; i++)
            if (IsSpawnPointFree(i)) freePoints.Add(i);

        return freePoints.Count > 0 ? freePoints[RandomRange(0, freePoints.Count)] : -1;
    }

    // Remplit freePoints avec au plus count points libres, tirés au hasard (même mélange
    // qu'avant, donc même suite de tirages). Rend le nombre de points retenus.
    int CollectAvailableSpawnPoints(int count)
    {
        freePoints.Clear();
        if (spawnPoints == null || spawnPointBusyUntil == null) return 0;

        for (int i = 0; i < spawnPoints.Length; i++)
            if (IsSpawnPointFree(i)) freePoints.Add(i);

        for (int i = 0; i < freePoints.Count; i++)
        {
            int temp = freePoints[i];
            int randomIndex = RandomRange(i, freePoints.Count);
            freePoints[i] = freePoints[randomIndex];
            freePoints[randomIndex] = temp;
        }

        if (freePoints.Count > count) freePoints.RemoveRange(count, freePoints.Count - count);
        return freePoints.Count;
    }

    bool IsLineAvailable(Vector3 position)
    {
        int lineKey = GetLineKey(position);

        if (!activeFruitsByLine.TryGetValue(lineKey, out var line))
            return true;

        line.RemoveAll(fruit => fruit == null);

        return line.Count == 0;
    }

    void RemoveFruitFromLine(GameObject fruit)
    {
        foreach (var line in activeFruitsByLine)
        {
            if (line.Value.Remove(fruit)) break;
        }
    }

    public void StopSpawning()
    {
        StopAllCoroutines();
        spawnCoroutine = null;
        falling.Clear();
        if (spawnPointBusyUntil != null) System.Array.Clear(spawnPointBusyUntil, 0, spawnPointBusyUntil.Length);
        PoolManager.Instance?.StopCleanup();
    }

    void OnDrawGizmos()
    {
        if (spawnPoints != null)
        {
            for (int i = 0; i < spawnPoints.Length; i++)
            {
                if (spawnPoints[i] != null)
                {
                    bool isOccupied = spawnPointBusyUntil != null && i < spawnPointBusyUntil.Length && Time.time < spawnPointBusyUntil[i];
                    bool isLineAvailable = IsLineAvailable(spawnPoints[i].position);
                    
                    if (!isLineAvailable)
                        Gizmos.color = Color.red;
                    else if (isOccupied)
                        Gizmos.color = Color.yellow;
                    else
                        Gizmos.color = Color.green;
                    
                    Gizmos.DrawWireSphere(spawnPoints[i].position, 0.3f);
                    
                    Gizmos.color = Color.blue;
                    Vector3 lineStart = spawnPoints[i].position + Vector3.left * 2f;
                    Vector3 lineEnd = spawnPoints[i].position + Vector3.right * 2f;
                    Gizmos.DrawLine(lineStart, lineEnd);
                }
            }
        }
    }
}