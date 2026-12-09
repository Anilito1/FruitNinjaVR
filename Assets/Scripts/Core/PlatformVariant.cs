using UnityEngine;

// Variante de plateforme d'un asset lourd (cours 1, d28 : prefab variants QuestVariant / PCVRVariant).
// Les scènes et les prefabs de jeu ne référencent que du contenu Quest : rien de PCVR n'entre dans
// l'APK. AssetLoader charge par Addressables la variante de la plateforme (adresse = key, label
// PCVR ou Quest), puis l'applique :
//   instantiate : la variante est instanciée sous cet objet (décor : dojo) ;
//   sinon       : mesh et matériaux sont copiés renderer par renderer (bombe, avatar), comme pour le
//                 katana ; le GameObject, le rig, les références sérialisées et le pooling restent.
// Correspondance des renderers : un seul de chaque côté, appariés directement ; sinon par nom.
public class PlatformVariant : MonoBehaviour
{
    public string key;
    public bool instantiate;
    [Tooltip("Faux : garde les matériaux de la scène (ghost), seul le mesh change.")]
    public bool copyMaterials = true;

    GameObject applied;

    // Les instances créées après le préchargement (bombes du pool) s'appliquent elles-mêmes.
    void Start()
    {
        var variant = AssetLoader.Instance != null ? AssetLoader.Instance.Variant(key) : null;
        if (variant != null) Apply(variant);
    }

    public void Apply(GameObject variant)
    {
        if (applied == variant) return;
        applied = variant;
        if (instantiate)
        {
            Instantiate(variant, transform, false);
            return;
        }
        var sources = variant.GetComponentsInChildren<Renderer>(true);
        var targets = GetComponentsInChildren<Renderer>(true);
        foreach (var target in targets)
        {
            var source = sources.Length == 1 && targets.Length == 1 ? sources[0] : FindByName(sources, target.name);
            if (source == null || source.GetType() != target.GetType()) continue;
            var mesh = MeshOf(source);
            if (mesh == null) continue;
            if (target is SkinnedMeshRenderer skinned) skinned.sharedMesh = mesh;
            else if (target.TryGetComponent(out MeshFilter filter)) filter.sharedMesh = mesh;
            if (target.TryGetComponent(out MeshCollider meshCollider)) meshCollider.sharedMesh = mesh;
            target.sharedMaterials = copyMaterials ? source.sharedMaterials : Resize(target.sharedMaterials, mesh.subMeshCount);
        }
    }

    static Renderer FindByName(Renderer[] renderers, string name)
    {
        foreach (var r in renderers)
            if (r.name == name) return r;
        return null;
    }

    static Mesh MeshOf(Renderer r) =>
        r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;

    // Un matériau par sous-mesh : en trop, Unity redessinerait le dernier sous-mesh.
    static Material[] Resize(Material[] materials, int count)
    {
        var result = new Material[count];
        for (int i = 0; i < count; i++) result[i] = materials[Mathf.Min(i, materials.Length - 1)];
        return result;
    }
}
