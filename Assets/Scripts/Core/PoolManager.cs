using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Point d'entrée des pools fruits / bonus / bombes (Part 2, Task 1).
// Un pool PAR PREFAB : les instances ne changent jamais de type en cours de vie.
//
// Stocks initiaux justifiés à partir des mesures « avant » (docs/part2/mesures-avant) :
//   - pic d'instances fruits vivantes mesuré : 10 (toutes variétés confondues, Normal).
//     Pic PAR VARIÉTÉ ≈ 2-3 ; stock 4 par fruit ordinaire couvre le pic sans croissance
//     dans le scénario bench, tout en restant modeste (8 variétés × 4 = 32 instances).
//   - bonus : 7 % des spawns, pic observé 1-2 → stock 2.
//   - bombes : ~10 % des spawns, durée de vie longue (10 s + explosion ~2 s) → stock 4.
// Les pools peuvent croître au-delà (maxSize = 0) si une difficulté plus rapide l'exige.
public class PoolManager : MonoBehaviour
{
    public static PoolManager Instance { get; private set; }

    [Header("Stocks initiaux")]
    public int fruitStock = 4;
    public int bonusStock = 2;
    public int bombStock = 4;

    [SerializeField, Min(1)] int maxActiveObjects = 16;
    [SerializeField, Range(0.2f, 0.5f)] float cleanupInterval = 0.3f;
    [SerializeField, Min(1f)] float maxDistance = 25f;
    [SerializeField, Min(1f)] float maxLifetime = 10f;
    readonly List<GameObject> active = new List<GameObject>();
    readonly Dictionary<GameObject, float> activeSince = new Dictionary<GameObject, float>();
    Coroutine cleanup;

    public int CurrentActiveObjects => active.Count;
    public bool CanSpawn => active.Count < maxActiveObjects;
    public event System.Action<GameObject> Returned;
    public event System.Action<GameObject> Spawned;   // Ghost Run : numérote les fruits et bombes de la manche

    readonly Dictionary<GameObject, GameObjectPool> poolsByPrefab = new Dictionary<GameObject, GameObjectPool>();

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Crée (ou retrouve) le pool du prefab et préchauffe son stock.
    // Appelé par FruitSpawner.Start et par AssetLoader (Addressables).
    public GameObjectPool Warm(GameObject prefab, int stock)
    {
        if (prefab == null) return null;
        if (poolsByPrefab.TryGetValue(prefab, out var existing)) return existing;
        var pool = gameObject.AddComponent<GameObjectPool>();
        pool.Init(prefab, stock);
        pool.InstanceReturned += Unregister;
        poolsByPrefab[prefab] = pool;
        return pool;
    }

    public GameObjectPool GetPool(GameObject prefab)
    {
        if (prefab == null) return null;
        poolsByPrefab.TryGetValue(prefab, out var pool);
        return pool;
    }

    public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        if (!CanSpawn) return null;
        GameObjectPool pool = GetPool(prefab);
        GameObject instance = pool?.Get(position, rotation);
        if (instance != null)
        {
            active.Add(instance);
            activeSince[instance] = Time.time;
            Spawned?.Invoke(instance);
        }
        return instance;
    }

    public bool IsActive(GameObject instance) => active.Contains(instance);

    void Unregister(GameObject instance)
    {
        activeSince.Remove(instance);
        if (active.Remove(instance))
            Returned?.Invoke(instance);
    }

    public void StartCleanup(float minHeight, Vector3 center)
    {
        StopCleanup();
        cleanup = StartCoroutine(CleanupLoop(minHeight, center));
    }

    public void StopCleanup()
    {
        if (cleanup == null) return;
        StopCoroutine(cleanup);
        cleanup = null;
    }

    IEnumerator CleanupLoop(float minHeight, Vector3 center)
    {
        var wait = new WaitForSeconds(cleanupInterval);
        while (true)
        {
            yield return wait;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                GameObject instance = active[i];
                Vector3 position = instance.transform.position;
                bool inZone = position.y >= minHeight && (position - center).sqrMagnitude <= maxDistance * maxDistance;
                if (inZone && Time.time - activeSince[instance] < maxLifetime) continue;
                if (instance.TryGetComponent(out FruitController fruit) && !fruit.WasSliced)
                    GameManager.Instance?.OnFruitMissed(instance);
                instance.GetComponent<PooledObject>().ReturnToPool();
            }
        }
    }

    public void ReturnAllActive()
    {
        for (int i = active.Count - 1; i >= 0; i--)
            active[i].GetComponent<PooledObject>().ReturnToPool();
    }

    public int StockFor(GameObject prefab)
    {
        if (prefab == null) return 0;
        if (prefab.GetComponent<BombController>() != null) return bombStock;
        var fc = prefab.GetComponent<FruitController>();
        if (fc != null && fc.isSpecial) return bonusStock;
        return fruitStock;
    }
}