using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class Slicer : MonoBehaviour
{
    [Header("Physics Settings")]
    public float sliceForce = 0.3f;
    public float sliceTorque = 0.1f;
    public float slicedMass = 0.5f;

    [Tooltip("Tolérance géométrique pour la détection d'intersections avec le plan")]
    public float epsilon = 1e-5f;

    // -------------------- pooling des morceaux (Part 2, Task 2) --------------------
    // Pool de GameObjects « morceau » (template créé une fois) + RÉUTILISATION des Mesh :
    // chaque morceau garde son Mesh, réécrit à chaque coupe (Clear + SetVertices...),
    // au lieu d'un new Mesh + new GameObject ×2 par coupe. La découpe est inchangée.
    // Matériau de cap : un cache PAR COULEUR (les couleurs viennent d'une palette fixe
    // de fruits) au lieu d'un new Material par coupe.
    [SerializeField] Material dissolveMaterial;
    [SerializeField] DissolvablePiece.Strategy dissolveStrategy;
    GameObject pieceTemplate;
    GameObjectPool piecePool;
    readonly Dictionary<Color, Material> capMaterialCache = new Dictionary<Color, Material>();
    [Tooltip("Stock initial de morceaux. Justification : ~2,9 coupes/s × 2 morceaux × ~2,5 s de chute ≈ 15 morceaux vivants (mesures avant : pic 16) ; 24 couvre les rafales.")]
    public int piecePoolStock = 24;

    // -------------------- zéro allocation par coupe (projet final, L2) --------------------
    // Les données lues sur le mesh source (vertices, normales, UV, triangles) sont copiées à la
    // première coupe d'un sharedMesh ; le nom des morceaux, le tag et la couleur de cap à la
    // première coupe d'un objet source (un fruit poolé revient avec le même nom et le même
    // matériau). Tous les tampons de travail sont des champs vidés à chaque coupe, sans LINQ
    // ni closure.
    sealed class SourceMesh
    {
        public Vector3[] vertices;
        public Vector3[] normals;
        public Vector2[] uvs;
        public int[] triangles;
    }

    sealed class SourceInfo
    {
        public string nameA, nameB, tag;
        public bool hasCapColor;
        public Color capColor;
    }

    readonly Dictionary<Mesh, SourceMesh> meshCache = new Dictionary<Mesh, SourceMesh>();
    readonly Dictionary<GameObject, SourceInfo> sourceCache = new Dictionary<GameObject, SourceInfo>();
    Vector3[] worldPositions = new Vector3[0];
    Vector3[] worldNormals = new Vector3[0];

    readonly List<Triangle> surfaceA = new List<Triangle>();
    readonly List<Triangle> surfaceB = new List<Triangle>();
    readonly List<Triangle> capsA = new List<Triangle>();
    readonly List<Triangle> capsB = new List<Triangle>();
    readonly List<Segment> cutSegments = new List<Segment>();

    readonly VertexData[] posVerts = new VertexData[3];
    readonly float[] posDists = new float[3];
    readonly VertexData[] negVerts = new VertexData[3];
    readonly float[] negDists = new float[3];

    readonly Dictionary<long, int> gridToIndex = new Dictionary<long, int>();
    readonly List<Vector3> welded = new List<Vector3>();
    readonly List<Vector2> welded2D = new List<Vector2>();
    readonly List<List<int>> adjacency = new List<List<int>>();
    int adjacencyCount;
    bool[] usedPoints = new bool[0];
    readonly List<int> loopIds = new List<int>();
    readonly List<Vector3> ring = new List<Vector3>();
    readonly List<Vector3> orderedRing = new List<Vector3>();
    readonly List<float> ringAngles = new List<float>();

    Vector3[] meshVertices = new Vector3[0];
    Vector3[] meshNormals = new Vector3[0];
    Vector2[] meshUVs = new Vector2[0];
    int[] surfaceIndices = new int[0];
    int[] capIndices = new int[0];
    readonly Material[] pieceMaterials = new Material[2];
    Color? sliceEdgeColor;

    // Parents de coupe (objets sans MeshFilter) poolés : un parent vide est libre.
    readonly List<Transform> sliceParents = new List<Transform>();

    void Start() => EnsurePiecePool();

    void InitializePiece(GameObject piece)
    {
        if (dissolveMaterial == null) return;
        var dissolve = piece.AddComponent<DissolvablePiece>();
        dissolve.Initialize(dissolveMaterial, dissolveStrategy);
        dissolve.Finished += ReleasePiece;
    }

    static void ReleasePiece(DissolvablePiece piece)
    {
        if (piece.TryGetComponent(out PooledObject pooled))
            pooled.ReturnToPool();
        else
            Destroy(piece.gameObject);
    }

    void EnsurePiecePool()
    {
        if (piecePool != null) return;
        if (pieceTemplate == null)
        {
            pieceTemplate = new GameObject("SlicedPieceTemplate");
            pieceTemplate.AddComponent<MeshFilter>();
            pieceTemplate.AddComponent<MeshRenderer>();
            pieceTemplate.AddComponent<SlicedPiece>();
            pieceTemplate.SetActive(false);
        }
        piecePool = gameObject.AddComponent<GameObjectPool>();
        piecePool.InstanceCreated += InitializePiece;
        piecePool.Init(pieceTemplate, piecePoolStock);
    }

    void OnDestroy()
    {
        // Destruction finale (fin de scène) : instances, template, matériaux de cap.
        if (piecePool != null) piecePool.DestroyAll();
        if (pieceTemplate != null) Destroy(pieceTemplate);
        foreach (var m in capMaterialCache.Values) if (m != null) Destroy(m);
        capMaterialCache.Clear();
        meshCache.Clear();
        sourceCache.Clear();
    }

    // -------------------- structs internes --------------------
    private struct VertexData
    {
        public Vector3 pos;
        public Vector3 normal;
        public Vector2 uv;
        public VertexData(Vector3 p, Vector3 n, Vector2 u) { pos = p; normal = n; uv = u; }
    }

    private struct Triangle
    {
        public VertexData a, b, c;
        public Triangle(VertexData v1, VertexData v2, VertexData v3) { a = v1; b = v2; c = v3; }
        public Vector3 FaceNormal() => Vector3.Cross(b.pos - a.pos, c.pos - a.pos).normalized;
    }

    private struct Segment
    {
        public Vector3 p0, p1;
        public Segment(Vector3 a, Vector3 b) { p0 = a; p1 = b; }
    }

    // API publique pour le slicing
    // edgeColor : liseré de dissolution des morceaux de cette coupe (Ghost Run : couleur du rival) ;
    // null : celui du matériau de dissolution.
    public void Slice(GameObject objectToSlice, Vector3 slicePoint, Vector3 sliceNormal, Color? capColorOverride = null,
                      Color? edgeColor = null)
    {
        sliceEdgeColor = edgeColor;
        SliceObject(objectToSlice, sliceNormal.normalized, slicePoint, out _, out _, capColorOverride);
        sliceEdgeColor = null;
    }

    // -------------------- couleur de cap --------------------
    private Color CapColorFromRenderer(Renderer rend)
    {
        Color sampledColor = GetColorFromMaterial(rend.sharedMaterial);
        if (IsWhiteColor(sampledColor))
            return GetFruitColorByName(rend.gameObject.name);
        return sampledColor;
    }

    private Color GetColorFromMaterial(Material mat)
    {
        if (mat.HasProperty("_BaseColor")) return mat.GetColor("_BaseColor");
        if (mat.HasProperty("_Color")) return mat.GetColor("_Color");
        return Color.yellow;
    }

    private Color GetFruitColorByName(string fruitName)
    {
        if (string.IsNullOrEmpty(fruitName)) return new Color(0.9f, 0.6f, 0.3f);

        string name = fruitName.ToLower();
        if (name.Contains("banana")) return new Color(1.0f, 0.95f, 0.8f);
        else if (name.Contains("coconut")) return new Color(0.98f, 0.92f, 0.84f);
        else if (name.Contains("greenapple")) return new Color(0.8f, 0.95f, 0.7f);
        else if (name.Contains("orange")) return new Color(1.0f, 0.65f, 0.3f);
        else if (name.Contains("pear")) return new Color(0.98f, 0.95f, 0.8f);
        else if (name.Contains("redapple")) return new Color(0.95f, 0.8f, 0.8f);
        else if (name.Contains("tomato")) return new Color(0.95f, 0.7f, 0.6f);
        else if (name.Contains("watermelon")) return new Color(0.95f, 0.6f, 0.6f);
        else if (name.Contains("apple")) return new Color(0.9f, 0.8f, 0.8f);
        else return new Color(0.9f, 0.7f, 0.5f);
    }

    private bool IsWhiteColor(Color color)
    {
        return color.r > 0.9f && color.g > 0.9f && color.b > 0.9f;
    }

    // -------------------- API publique --------------------
    public void SliceObject(GameObject objectToSlice, Vector3 planeNormal, Vector3 planePoint,
                            out GameObject sliceA, out GameObject sliceB, Color? capColorOverride = null)
    {
        sliceA = null; sliceB = null;

        // Un parent de coupe n'est pas recoupé (il serait détruit et sortirait du pool).
        if (sliceParents.Contains(objectToSlice.transform)) return;

        // Parent → regroupe les enfants meshés
        if (!objectToSlice.TryGetComponent(out MeshFilter _) && objectToSlice.transform.childCount > 0)
        {
            SliceParentObject(objectToSlice, planeNormal, planePoint, out sliceA, out sliceB);
            return;
        }

        SliceSingleObject(objectToSlice, planeNormal, planePoint, out sliceA, out sliceB, capColorOverride);
    }

    private void SliceParentObject(GameObject parent, Vector3 planeNormal, Vector3 planePoint,
                                   out GameObject sliceA, out GameObject sliceB)
    {
        SourceInfo info = GetSourceInfo(parent);
        Transform parentA = AcquireSliceParent(null);
        Transform parentB = AcquireSliceParent(parentA);
        parentA.name = info.nameA;
        parentB.name = info.nameB;

        Transform source = parent.transform;
        for (int i = 0; i < source.childCount; i++)
        {
            GameObject child = source.GetChild(i).gameObject;
            if (!child.TryGetComponent(out MeshFilter _)) continue;
            SliceSingleObject(child, planeNormal, planePoint, out GameObject a, out GameObject b, null);
            if (a != null) a.transform.SetParent(parentA, true);
            if (b != null) b.transform.SetParent(parentB, true);
        }

        // Un parent resté vide retourne de lui-même au stock (libre dès que childCount == 0).
        sliceA = parentA.childCount > 0 ? parentA.gameObject : null;
        sliceB = parentB.childCount > 0 ? parentB.gameObject : null;
        ReturnSource(parent);
    }

    private Transform AcquireSliceParent(Transform exclude)
    {
        for (int i = sliceParents.Count - 1; i >= 0; i--)
        {
            Transform t = sliceParents[i];
            if (t == null) { sliceParents.RemoveAt(i); continue; }
            if (t != exclude && t.childCount == 0) return t;
        }
        Transform created = new GameObject("SliceParent").transform;
        sliceParents.Add(created);
        return created;
    }

    // Pooling (Part 2, Task 1) : le fruit source RENTRE AU POOL au lieu d'être détruit.
    // Ses données de jeu seront réinitialisées à sa prochaine réactivation (OnEnable).
    void ReturnSource(GameObject go)
    {
        if (go.TryGetComponent(out PooledObject po))
            po.ReturnToPool();
        else
        {
            sourceCache.Remove(go);
            Destroy(go);
        }
    }

    // -------------------- cache par sharedMesh --------------------
    private SourceMesh GetSourceMesh(Mesh source)
    {
        if (meshCache.TryGetValue(source, out SourceMesh data)) return data;
        if (!source.isReadable) { Debug.LogError($"Mesh '{source.name}' is not readable! Activez Read/Write."); return null; }

        var verts = source.vertices;
        var norms = source.normals;
        var uvs = source.uv;
        var tris = new List<int>();
        var subMesh = new List<int>();
        for (int sm = 0; sm < source.subMeshCount; sm++)
        {
            source.GetTriangles(subMesh, sm);
            tris.AddRange(subMesh);
        }

        data = new SourceMesh
        {
            vertices = verts,
            normals = norms.Length == verts.Length ? norms : new Vector3[verts.Length],
            uvs = uvs.Length == verts.Length ? uvs : new Vector2[verts.Length],
            triangles = tris.ToArray(),
        };
        meshCache[source] = data;
        return data;
    }

    private SourceInfo GetSourceInfo(GameObject go)
    {
        if (sourceCache.TryGetValue(go, out SourceInfo info)) return info;
        info = new SourceInfo { nameA = go.name + "_Slice_A", nameB = go.name + "_Slice_B", tag = go.tag };
        sourceCache[go] = info;
        return info;
    }

    private Color CapColor(SourceInfo info, Renderer renderer)
    {
        if (!info.hasCapColor)
        {
            info.capColor = CapColorFromRenderer(renderer);
            info.hasCapColor = true;
        }
        return info.capColor;
    }

    // -------------------- cœur de découpe --------------------
    private void SliceSingleObject(GameObject go, Vector3 planeNormal, Vector3 planePoint,
                                   out GameObject sliceA, out GameObject sliceB, Color? capColorOverride)
    {
        sliceA = null; sliceB = null;

        // Un morceau déjà coupé n'est pas recoupé.
        if (go.TryGetComponent(out SlicedPiece _)) return;

        if (!go.TryGetComponent(out MeshFilter mf) || !go.TryGetComponent(out Renderer renderer) || mf.sharedMesh == null) return;

        SourceMesh data = GetSourceMesh(mf.sharedMesh);
        if (data == null) return;
        SourceInfo info = GetSourceInfo(go);

        Plane plane = new Plane(planeNormal, planePoint);

        // Passage en monde une fois par sommet (et non par coin de triangle). Pas de
        // TransformPoints en lot : ses arrondis diffèrent au dernier bit et feraient basculer
        // de côté un triangle posé sur le plan (classification à epsilon près).
        int vertexCount = data.vertices.Length;
        EnsureCapacity(ref worldPositions, vertexCount);
        EnsureCapacity(ref worldNormals, vertexCount);
        Transform t = go.transform;
        for (int i = 0; i < vertexCount; i++)
        {
            worldPositions[i] = t.TransformPoint(data.vertices[i]);
            worldNormals[i] = t.TransformDirection(data.normals[i]).normalized;
        }

        Material surfaceMat = renderer.sharedMaterial;
        Material capMatInstance = MakeCapMaterial(capColorOverride ?? CapColor(info, renderer));

        surfaceA.Clear();
        surfaceB.Clear();
        cutSegments.Clear();

        int[] tris = data.triangles;
        Vector2[] uvs = data.uvs;
        for (int i = 0; i < tris.Length; i += 3)
        {
            int i0 = tris[i]; int i1 = tris[i + 1]; int i2 = tris[i + 2];

            VertexData v0 = new VertexData(worldPositions[i0], worldNormals[i0], uvs[i0]);
            VertexData v1 = new VertexData(worldPositions[i1], worldNormals[i1], uvs[i1]);
            VertexData v2 = new VertexData(worldPositions[i2], worldNormals[i2], uvs[i2]);

            Vector3 originalN = Vector3.Cross(v1.pos - v0.pos, v2.pos - v0.pos).normalized;

            ClassifyAndSliceTriangle(plane, v0, v1, v2, originalN);
        }

        // Caps (boucles soudées → éventail)
        BuildCapsFromSegments(planeNormal, planePoint);

        // Meshes
        sliceA = BuildMesh(go, surfaceA, capsA, surfaceMat, capMatInstance, info.nameA, info.tag);
        sliceB = BuildMesh(go, surfaceB, capsB, surfaceMat, capMatInstance, info.nameB, info.tag);

        // Physique
        SetupSlicedPhysics(sliceA, planeNormal);
        SetupSlicedPhysics(sliceB, -planeNormal);

        ReturnSource(go);
    }

    static void EnsureCapacity<T>(ref T[] buffer, int size)
    {
        if (buffer.Length >= size) return;
        buffer = new T[Mathf.NextPowerOfTwo(size)];
    }

    private void AddTriangleAligned(List<Triangle> dst, Triangle t, Vector3 referenceNormal)
    {
        Vector3 n = t.FaceNormal();
        if (Vector3.Dot(n, referenceNormal) < 0f) dst.Add(new Triangle(t.a, t.c, t.b));
        else dst.Add(t);
    }

    private void ClassifyAndSliceTriangle(Plane plane, VertexData v0, VertexData v1, VertexData v2, Vector3 originalN)
    {
        float d0 = plane.GetDistanceToPoint(v0.pos);
        float d1 = plane.GetDistanceToPoint(v1.pos);
        float d2 = plane.GetDistanceToPoint(v2.pos);

        int s0 = SignWithEps(d0), s1 = SignWithEps(d1), s2 = SignWithEps(d2);

        if (s0 >= 0 && s1 >= 0 && s2 >= 0) { AddTriangleAligned(surfaceA, new Triangle(v0, v1, v2), originalN); return; }
        if (s0 <= 0 && s1 <= 0 && s2 <= 0) { AddTriangleAligned(surfaceB, new Triangle(v0, v1, v2), originalN); return; }

        int posCount = 0, negCount = 0;
        Split(v0, d0, ref posCount, ref negCount);
        Split(v1, d1, ref posCount, ref negCount);
        Split(v2, d2, ref posCount, ref negCount);

        if (posCount == 2 && negCount == 1)
        {
            VertexData va = posVerts[0]; float da = posDists[0];
            VertexData vb = posVerts[1]; float db = posDists[1];
            VertexData vc = negVerts[0]; float dc = negDists[0];

            VertexData i1 = LerpEdge(vc, va, dc, da);
            VertexData i2 = LerpEdge(vc, vb, dc, db);

            AddTriangleAligned(surfaceA, new Triangle(va, vb, i2), originalN);
            AddTriangleAligned(surfaceA, new Triangle(va, i2, i1), originalN);
            AddTriangleAligned(surfaceB, new Triangle(vc, i1, i2), originalN);

            cutSegments.Add(new Segment(i1.pos, i2.pos));
        }
        else if (posCount == 1 && negCount == 2)
        {
            VertexData va = negVerts[0]; float da = negDists[0];
            VertexData vb = negVerts[1]; float db = negDists[1];
            VertexData vc = posVerts[0]; float dc = posDists[0];

            VertexData i1 = LerpEdge(vc, va, dc, da);
            VertexData i2 = LerpEdge(vc, vb, dc, db);

            AddTriangleAligned(surfaceB, new Triangle(va, i1, vb), originalN);
            AddTriangleAligned(surfaceB, new Triangle(vb, i1, i2), originalN);
            AddTriangleAligned(surfaceA, new Triangle(vc, i2, i1), originalN);

            cutSegments.Add(new Segment(i1.pos, i2.pos));
        }
    }

    private void Split(VertexData v, float d, ref int posCount, ref int negCount)
    {
        if (d >= 0) { posVerts[posCount] = v; posDists[posCount] = d; posCount++; }
        else { negVerts[negCount] = v; negDists[negCount] = d; negCount++; }
    }

    private int SignWithEps(float d) => d > epsilon ? 1 : (d < -epsilon ? -1 : 0);

    private VertexData LerpEdge(VertexData vStart, VertexData vEnd, float dStart, float dEnd)
    {
        float t = dStart / (dStart - dEnd);
        Vector3 p = Vector3.Lerp(vStart.pos, vEnd.pos, t);
        Vector3 n = Vector3.Slerp(vStart.normal, vEnd.normal, t).normalized;
        Vector2 uv = Vector2.Lerp(vStart.uv, vEnd.uv, t);
        return new VertexData(p, n, uv);
    }

    // -------------------- reconstruction des caps --------------------
    private void BuildCapsFromSegments(Vector3 planeNormal, Vector3 planePoint)
    {
        capsA.Clear();
        capsB.Clear();
        if (cutSegments.Count == 0) return;

        // Base (u,v) du plan pour projeter en 2D
        Vector3 u = Vector3.Cross(planeNormal, Vector3.up);
        if (u.sqrMagnitude < 1e-6f) u = Vector3.Cross(planeNormal, Vector3.right);
        u.Normalize();
        Vector3 v = Vector3.Cross(planeNormal, u);

        // Taille de tolérance adaptée à l'échelle (0.05% du rayon). Mathf.Max à 2 arguments :
        // la surcharge à 3 arguments prend un params float[] alloué à chaque appel.
        float scaleRef = 0.0f;
        for (int i = 0; i < cutSegments.Count; i++)
        {
            Segment s = cutSegments[i];
            scaleRef = Mathf.Max(scaleRef, Mathf.Max((s.p0 - planePoint).magnitude, (s.p1 - planePoint).magnitude));
        }
        float tol = Mathf.Max(1e-4f, scaleRef * 5e-4f);     // monde
        float tol2 = tol * tol;

        // Quantization pour souder (on projette en 2D puis on arrondit)
        float q = tol * 2f; // taille de cellule de quantization
        gridToIndex.Clear();
        welded.Clear();
        welded2D.Clear();
        adjacencyCount = 0;

        // Graphe non orienté : pour chaque point, ses voisins dans l'ordre d'insertion
        // (même ordre de parcours que le HashSet d'origine, sans suppression).
        for (int i = 0; i < cutSegments.Count; i++)
        {
            Segment s = cutSegments[i];
            int a = Weld(s.p0, planePoint, u, v, q, tol2);
            int b = Weld(s.p1, planePoint, u, v, q, tol2);
            if (a == b) continue;
            EnsureAdjacency(Mathf.Max(a, b) + 1);
            AddNeighbor(adjacency[a], b);
            AddNeighbor(adjacency[b], a);
        }

        // Extraire tous les cycles fermés
        int pointCount = welded.Count;
        EnsureCapacity(ref usedPoints, pointCount);
        Array.Clear(usedPoints, 0, pointCount);

        for (int start = 0; start < pointCount; start++)
        {
            if (adjacencyCount <= start || adjacency[start].Count == 0) continue;
            if (usedPoints[start]) continue;

            // Suivi d'un cycle en choisissant à chaque fois le voisin le "plus angulairement proche"
            loopIds.Clear();
            int current = start;
            int prev = -1;

            // On tente d'avancer jusqu'à ce qu'on revienne au point de départ
            for (int safety = 0; safety < 4096; safety++)
            {
                loopIds.Add(current);
                usedPoints[current] = true;

                List<int> neighbors = adjacency[current];
                int next = -1;
                if (neighbors.Count == 0) break;

                if (prev < 0)
                {
                    // 1er pas : prends n'importe quel voisin
                    next = neighbors[0];
                }
                else
                {
                    // Choisir le voisin le plus "dans la continuité" (max cos angle en 2D)
                    Vector2 dirIn = welded2D[current] - welded2D[prev];
                    float bestDot = -999f;
                    for (int k = 0; k < neighbors.Count; k++)
                    {
                        int nb = neighbors[k];
                        if (nb == prev) continue;
                        Vector2 dirOut = welded2D[nb] - welded2D[current];
                        float dot = Vector2.Dot(dirIn.normalized, dirOut.normalized);
                        if (dot > bestDot) { bestDot = dot; next = nb; }
                    }
                    if (next < 0) next = prev; // cul-de-sac
                }

                // Si on se ferme (proche du départ), on a un cycle
                if (next >= 0 && (welded[next] - welded[start]).sqrMagnitude <= tol2 && loopIds.Count >= 3)
                {
                    ring.Clear();
                    for (int k = 0; k < loopIds.Count; k++) ring.Add(welded[loopIds[k]]);
                    TriangulateCapLoop(planeNormal, u, v);
                    break;
                }

                // Avancer
                if (next < 0 || neighbors.Count == 1) break; // pas de boucle
                prev = current;
                current = next;
            }
        }
    }

    private int Weld(Vector3 p, Vector3 planePoint, Vector3 u, Vector3 v, float q, float tol2)
    {
        Vector3 d = p - planePoint;
        float px = Vector3.Dot(d, u);
        float py = Vector3.Dot(d, v);
        int gx = Mathf.RoundToInt(px / q);
        int gy = Mathf.RoundToInt(py / q);
        long key = ((long)gx << 32) | (uint)gy;

        // si proche, réutilise
        if (gridToIndex.TryGetValue(key, out int idx) && (welded[idx] - p).sqrMagnitude <= tol2) return idx;

        int ni = welded.Count;
        welded.Add(p);
        welded2D.Add(new Vector2(px, py));
        gridToIndex[key] = ni;
        return ni;
    }

    private void EnsureAdjacency(int n)
    {
        while (adjacencyCount < n)
        {
            if (adjacencyCount < adjacency.Count) adjacency[adjacencyCount].Clear();
            else adjacency.Add(new List<int>(4));
            adjacencyCount++;
        }
    }

    static void AddNeighbor(List<int> neighbors, int id)
    {
        if (!neighbors.Contains(id)) neighbors.Add(id);
    }

    private void TriangulateCapLoop(Vector3 planeNormal, Vector3 u, Vector3 v)
    {
        if (ring.Count < 3) return;

        // Centre géométrique
        Vector3 center = Vector3.zero;
        for (int i = 0; i < ring.Count; i++) center += ring[i];
        center /= ring.Count;

        // Ordonner par angle en 2D autour du centre (tri par insertion stable, comme OrderBy)
        orderedRing.Clear();
        ringAngles.Clear();
        for (int i = 0; i < ring.Count; i++)
        {
            Vector3 p = ring[i];
            float ang = Mathf.Atan2(Vector3.Dot(p - center, v), Vector3.Dot(p - center, u));
            int j = ringAngles.Count;
            while (j > 0 && ringAngles[j - 1] > ang) j--;
            ringAngles.Insert(j, ang);
            orderedRing.Insert(j, p);
        }

        VertexData c = new VertexData(center, planeNormal, Vector2.zero);
        for (int i = 0; i < orderedRing.Count; i++)
        {
            var a = new VertexData(orderedRing[i], planeNormal, Vector2.zero);
            var b = new VertexData(orderedRing[(i + 1) % orderedRing.Count], planeNormal, Vector2.zero);
            capsA.Add(new Triangle(c, a, b));   // face 1
            capsB.Add(new Triangle(c, b, a));   // face 2 (inversée)
        }
    }

    // -------------------- construction mesh --------------------
    private GameObject BuildMesh(GameObject original, List<Triangle> surface, List<Triangle> caps,
                                 Material surfaceMat, Material capMat, string name, string tag)
    {
        if (surface.Count == 0 && caps.Count == 0) return null;

        // Pooling (Part 2, Task 2) : instance réutilisée ; le Mesh existant est réécrit plus bas.
        EnsurePiecePool();
        Transform source = original.transform;
        GameObject go = piecePool.Get(source.position, source.rotation);
        go.name = name;
        go.tag = tag;
        go.layer = original.layer;
        Transform t = go.transform;
        t.localScale = source.localScale;
        var mf = go.GetComponent<MeshFilter>();

        Mesh mesh = mf.sharedMesh;
        if (mesh != null)
        {
            mesh.Clear(); // réutilisation du même Mesh (pas de nouvelle allocation GPU)
        }
        else
        {
            mesh = new Mesh();
            mesh.name = "SlicedPieceMesh";
        }

        int vertexCount = (surface.Count + caps.Count) * 3;
        mesh.indexFormat = vertexCount > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
        EnsureCapacity(ref meshVertices, vertexCount);
        EnsureCapacity(ref meshNormals, vertexCount);
        EnsureCapacity(ref meshUVs, vertexCount);
        EnsureCapacity(ref surfaceIndices, surface.Count * 3);
        EnsureCapacity(ref capIndices, caps.Count * 3);

        bool negativeScale = (t.lossyScale.x * t.lossyScale.y * t.lossyScale.z) < 0f;
        int count = PushTriangles(surface, surfaceIndices, 0, negativeScale);
        PushTriangles(caps, capIndices, count, negativeScale);

        // Retour en local du morceau, en lot : les arrondis peuvent différer au dernier bit de
        // InverseTransformPoint par sommet, sans effet sur la topologie (déjà fixée ci-dessus).
        t.InverseTransformPoints(new Span<Vector3>(meshVertices, 0, vertexCount));
        t.InverseTransformDirections(new Span<Vector3>(meshNormals, 0, vertexCount));
        for (int i = 0; i < vertexCount; i++) meshNormals[i] = meshNormals[i].normalized;

        mesh.SetVertices(meshVertices, 0, vertexCount);
        mesh.SetNormals(meshNormals, 0, vertexCount);
        mesh.SetUVs(0, meshUVs, 0, vertexCount);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(surfaceIndices, 0, surface.Count * 3, 0, true);
        mesh.SetTriangles(capIndices, 0, caps.Count * 3, 1, true);
        mesh.RecalculateBounds();

        mf.sharedMesh = mesh;
        if (go.TryGetComponent(out DissolvablePiece dissolve))
        {
            dissolve.ResetForReuse(surfaceMat, capMat, sliceEdgeColor ?? dissolveMaterial.GetColor(DissolvablePiece.EdgeColorId));
            dissolve.StartDissolve();
        }
        else
        {
            pieceMaterials[0] = surfaceMat;
            pieceMaterials[1] = capMat;
            go.GetComponent<MeshRenderer>().sharedMaterials = pieceMaterials;
        }
        return go;
    }

    // Écrit les sommets en monde ; les index de chaque sous-mesh partent de 0 dans leur tableau.
    private int PushTriangles(List<Triangle> triangles, int[] indices, int baseVertex, bool negativeScale)
    {
        int vi = baseVertex;
        for (int i = 0; i < triangles.Count; i++)
        {
            Triangle tri = triangles[i];
            meshVertices[vi] = tri.a.pos; meshVertices[vi + 1] = tri.b.pos; meshVertices[vi + 2] = tri.c.pos;
            meshNormals[vi] = tri.a.normal; meshNormals[vi + 1] = tri.b.normal; meshNormals[vi + 2] = tri.c.normal;
            meshUVs[vi] = tri.a.uv; meshUVs[vi + 1] = tri.b.uv; meshUVs[vi + 2] = tri.c.uv;

            int k = i * 3;
            indices[k] = vi;
            indices[k + 1] = negativeScale ? vi + 2 : vi + 1;
            indices[k + 2] = negativeScale ? vi + 1 : vi + 2;
            vi += 3;
        }
        return vi;
    }

    // -------------------- matériau cap --------------------
    private Material MakeCapMaterial(Color finalColor)
    {
        // Pooling (Part 2, Task 2) : cache PAR COULEUR — les couleurs de cap viennent d'une
        // palette fixe (couleurs des fruits), donc quelques matériaux partagés au lieu d'un
        // new Material par coupe. Détruits uniquement à la fin (OnDestroy du Slicer).
        if (capMaterialCache.TryGetValue(finalColor, out var cached) && cached != null)
            return cached;

        // Shader prioritaire URP Unlit
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        if (sh == null) sh = Shader.Find("Standard");
        Material m = new Material(sh);
        capMaterialCache[finalColor] = m;

        // Appliquer la couleur
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", finalColor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", finalColor);

        // Supprimer les textures
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);

        // Rendre double-face
        if (m.HasProperty("_Cull")) m.SetInt("_Cull", (int)CullMode.Off);
        if (m.HasProperty("_CullMode")) m.SetInt("_CullMode", (int)CullMode.Off);

        return m;
    }

    // -------------------- physique --------------------
    private void SetupSlicedPhysics(GameObject slice, Vector3 forceDirection)
    {
        if (slice == null) return;

        // Pooling (Part 2) : les composants physique sont RÉUTILISÉS, plus d'AddComponent
        // par coupe. Un seul collider primitif actif par morceau, reconfiguré selon la forme.
        if (!slice.TryGetComponent(out SphereCollider sphere)) sphere = slice.AddComponent<SphereCollider>();
        if (!slice.TryGetComponent(out CapsuleCollider capsule)) capsule = slice.AddComponent<CapsuleCollider>();
        if (!slice.TryGetComponent(out BoxCollider box)) box = slice.AddComponent<BoxCollider>();

        Collider active = ConfigureOptimalCollider(slice, sphere, capsule, box);
        sphere.enabled = active == sphere;
        capsule.enabled = active == capsule;
        box.enabled = active == box;

        if (!slice.TryGetComponent(out Rigidbody rb)) rb = slice.AddComponent<Rigidbody>();
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = false;
        rb.constraints = RigidbodyConstraints.None;
        rb.useGravity = true;
        rb.mass = slicedMass;

        rb.AddForce(forceDirection.normalized * sliceForce, ForceMode.Impulse);
        rb.AddTorque(UnityEngine.Random.insideUnitSphere * sliceTorque, ForceMode.Impulse);
    }

    private Collider ConfigureOptimalCollider(GameObject slice, SphereCollider sphere, CapsuleCollider capsule, BoxCollider box)
    {
        Bounds b = slice.GetComponent<MeshFilter>().sharedMesh.bounds;
        Vector3 size = b.size;

        if (Mathf.Abs(size.x - size.y) < 0.1f && Mathf.Abs(size.x - size.z) < 0.1f)
        { sphere.center = b.center; sphere.radius = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) * 0.5f; return sphere; }
        else if (size.y > size.x * 1.5f && size.y > size.z * 1.5f)
        { capsule.center = b.center; capsule.height = size.y; capsule.radius = Mathf.Max(size.x, size.z) * 0.5f; capsule.direction = 1; return capsule; }
        else
        { box.center = b.center; box.size = size; return box; }
    }
}
