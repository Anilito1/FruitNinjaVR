using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

// Variantes de plateforme (lot L1b) : bascule PCVR ↔ Quest des quatre assets lourds (dojo, bombe,
// avatar, katana), chargés par Addressables avec le label de chaque plateforme. Le build Linux ne
// contient que les groupes PCVR : la bascule Quest n'y est montrée que si ses groupes sont présents.
public class VariantDemo : DemoScenario
{
    public override string Id => "variantes";
    public override string Title => "Variantes PCVR / Quest (Addressables, prefab variants)";
    public override string Origin => "lot L1b";
    public override float Duration => 20f;

    static readonly string[] Keys = { AssetLoader.DojoKey, AssetLoader.BombKey, AssetLoader.AvatarKey, AssetLoader.KatanaKey };
    static readonly string[] Labels = { AssetLoader.PcvrLabel, AssetLoader.QuestLabel };

    readonly Dictionary<(string key, string label), GameObject> loaded = new Dictionary<(string, string), GameObject>();
    readonly List<AsyncOperationHandle> handles = new List<AsyncOperationHandle>();
    readonly Dictionary<string, GameObject> dojos = new Dictionary<string, GameObject>();
    readonly List<GameObject> hiddenDojo = new List<GameObject>();
    Transform dojoSlot;
    GameObject bomb;

    public override IEnumerator Run(DemoDirector demo)
    {
        demo.ThirdPerson(new Vector3(1.5f, 1.7f, 2.1f), new Vector3(0.2f, 1.1f, 0.4f), 55f);
        bomb = demo.Place(demo.BombPrefab, new Vector3(0.5f, 1.3f, 0.9f), 20f);
        bomb.GetComponent<Rigidbody>().isKinematic = true;

        foreach (var key in Keys)
            foreach (var label in Labels)
                yield return Load(key, label);

        dojoSlot = Object.FindObjectsByType<PlatformVariant>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .First(v => v.key == AssetLoader.DojoKey && v.instantiate).transform;
        foreach (Transform child in dojoSlot)
            if (child.gameObject.activeSelf) hiddenDojo.Add(child.gameObject);
        hiddenDojo.ForEach(go => go.SetActive(false));

        var available = Labels.Where(l => Keys.All(k => loaded.ContainsKey((k, l)))).ToList();
        string missing = string.Join(", ", Labels.Except(available));
        for (int i = 0; i < 4; i++)
        {
            string label = available.Count > 0 ? available[i % available.Count] : null;
            if (label != null) Show(label);
            demo.Info((label != null ? Stats(label) : "Aucune variante chargée.") +
                      (missing.Length > 0 ? $"\nVariante(s) {missing} absente(s) de ce build (groupes Addressables non construits pour cette plateforme)." : ""));
            yield return new WaitForSeconds(1.5f);
            if (i < available.Count) demo.Shot(label.ToLowerInvariant());
            yield return new WaitForSeconds(3f);
        }
    }

    public override void Cleanup(DemoDirector demo)
    {
        foreach (var go in dojos.Values) Object.Destroy(go);
        hiddenDojo.ForEach(go => { if (go != null) go.SetActive(true); });
        var loader = AssetLoader.Instance;
        foreach (var target in Object.FindObjectsByType<PlatformVariant>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (!target.instantiate && loader.Variant(target.key) != null) target.Apply(loader.Variant(target.key));
        if (loaded.TryGetValue((AssetLoader.KatanaKey, AssetLoader.PlatformLabel), out var katana)) KatanaVariantApplier.Apply(katana);
        handles.ForEach(h => Addressables.Release(h));
        handles.Clear();
        loaded.Clear();
        dojos.Clear();
        hiddenDojo.Clear();
        bomb = null;
    }

    IEnumerator Load(string key, string label)
    {
        var locations = Addressables.LoadResourceLocationsAsync(new List<object> { key, label }, Addressables.MergeMode.Intersection, typeof(GameObject));
        yield return locations;
        if (locations.Status == AsyncOperationStatus.Succeeded && locations.Result.Count == 1)
        {
            var asset = Addressables.LoadAssetAsync<GameObject>(locations.Result[0]);
            yield return asset;
            handles.Add(asset);
            if (asset.Status == AsyncOperationStatus.Succeeded) loaded[(key, label)] = asset.Result;
        }
        Addressables.Release(locations);
    }

    void Show(string label)
    {
        if (!dojos.ContainsKey(label)) dojos[label] = Object.Instantiate(loaded[(AssetLoader.DojoKey, label)], dojoSlot, false);
        foreach (var pair in dojos) pair.Value.SetActive(pair.Key == label);
        foreach (var target in Object.FindObjectsByType<PlatformVariant>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (!target.instantiate && loaded.TryGetValue((target.key, label), out var variant)) target.Apply(variant);
        KatanaVariantApplier.Apply(loaded[(AssetLoader.KatanaKey, label)]);
    }

    string Stats(string label)
    {
        var avatar = GameObject.Find("PlayerAvatar");
        var katana = Object.FindFirstObjectByType<KatanaSlicer>();
        return $"Variante {label} (label Addressables)\n" +
               $"  Dojo : {Triangles(dojos[label])} triangles · Bombe : {Triangles(bomb)} · " +
               $"Avatar : {Triangles(avatar)} · Katana : {Triangles(katana.gameObject)}";
    }

    static string Triangles(GameObject root)
    {
        long triangles = 0;
        int slots = 0;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>())
        {
            var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                : renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            if (mesh == null) continue;
            for (int i = 0; i < mesh.subMeshCount; i++) triangles += mesh.GetIndexCount(i) / 3;
            slots += renderer.sharedMaterials.Length;
        }
        return $"{triangles:N0} ({slots} mat.)";
    }
}
