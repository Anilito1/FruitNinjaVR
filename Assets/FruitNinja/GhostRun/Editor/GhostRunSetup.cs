using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Monte le Ghost Run dans InteractionScene :
//  - RivalAvatar + RivalRig : copie de GhostAvatar + GhostRig (avatar, IK, PlatformVariant « Avatar »,
//    donc variante Quest sur Quest), sans GesturePlayer : le ghost tutoriel de la Part 4 reste intact ;
//  - matériau fantôme violet M_Ghost_Rival (« second ghost d'une autre couleur ») ;
//  - GhostRun, désactivé : la démo « ghost-run » l'active.
// Relancer l'outil remplace le rival existant.
//   Unity -batchmode -quit -projectPath . -executeMethod GhostRunSetup.Run -logFile <log>
public static class GhostRunSetup
{
    const string ScenePath = "Assets/Scenes/InteractionScene.unity";
    const string GhostMaterialPath = "Assets/FruitNinja/Avatar/Shaders/M_Ghost.mat";
    const string MaterialFolder = "Assets/FruitNinja/GhostRun/Materials";
    const string RivalMaterialPath = MaterialFolder + "/M_Ghost_Rival.mat";
    static readonly Color RivalColor = new Color(0.75f, 0.3f, 1f);

    [MenuItem("Tools/Fruit Ninja/Ghost Run : monter le rival")]
    public static void Run()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        foreach (var name in new[] { "RivalAvatar", "RivalRig", "GhostRun" })
        {
            var old = GameObject.Find(name);
            if (old != null) Object.DestroyImmediate(old);
        }

        var material = RivalMaterial();
        var (rival, rivalRig) = CloneGhost();
        Object.DestroyImmediate(rival.GetComponent<GesturePlayer>());
        var ghost = new SerializedObject(rival.GetComponent<GestureGhost>());
        ghost.FindProperty("hideHead").boolValue = false;   // à côté du joueur, pas superposé
        ghost.ApplyModifiedPropertiesWithoutUndo();
        foreach (var renderer in rival.GetComponentsInChildren<Renderer>(true))
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            renderer.sharedMaterials = materials;
        }

        var head = rivalRig.Find("RivalHead");
        var left = rivalRig.Find("RivalLeft");
        var right = rivalRig.Find("RivalRight");
        var score = new GameObject("RivalScore").AddComponent<TextMeshPro>();
        score.transform.SetParent(rivalRig, false);
        score.fontSize = 3f;
        score.alignment = TextAlignmentOptions.Center;
        score.color = RivalColor;
        score.rectTransform.sizeDelta = new Vector2(1.2f, 0.3f);
        score.text = "Rival 0";

        var player = rival.AddComponent<GhostRunRival>();
        var p = new SerializedObject(player);
        p.FindProperty("proxyHead").objectReferenceValue = head;
        p.FindProperty("proxyLeft").objectReferenceValue = left;
        p.FindProperty("proxyRight").objectReferenceValue = right;
        p.FindProperty("edgeColor").colorValue = RivalColor;
        p.FindProperty("bladeMaterial").objectReferenceValue = material;
        p.FindProperty("scoreText").objectReferenceValue = score;
        p.ApplyModifiedPropertiesWithoutUndo();

        var body = new SerializedObject(GameObject.Find("PlayerAvatar").GetComponent<AvatarBodyDriver>());
        var run = new GameObject("GhostRun").AddComponent<GhostRun>();
        var r = new SerializedObject(run);
        foreach (var field in new[] { "head", "leftController", "rightController", "floor" })
            r.FindProperty(field).objectReferenceValue = body.FindProperty(field).objectReferenceValue;
        r.FindProperty("playerAnimator").objectReferenceValue = GameObject.Find("PlayerAvatar").GetComponent<Animator>();
        r.FindProperty("rival").objectReferenceValue = player;
        r.ApplyModifiedPropertiesWithoutUndo();
        run.enabled = false;

        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[GhostRunSetup] {ScenePath} : {rival.name} + {rivalRig.name} (copie de GhostAvatar + GhostRig), " +
                  $"{RivalMaterialPath}, GhostRun (désactivé)");
    }

    static Material RivalMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(RivalMaterialPath);
        if (material == null)
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets/FruitNinja/GhostRun", "Materials");
            material = new Material(AssetDatabase.LoadAssetAtPath<Material>(GhostMaterialPath));
            AssetDatabase.CreateAsset(material, RivalMaterialPath);
        }
        material.SetColor("_Color", RivalColor);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
        return material;
    }

    // Copie GhostAvatar et GhostRig ensemble : Instantiate ne remappe que les références internes
    // à la hiérarchie copiée (contraintes d'IK et AvatarBodyDriver → proxys copiés). Les originaux
    // reprennent ensuite leur place exacte dans la scène.
    static (GameObject rival, Transform rivalRig) CloneGhost()
    {
        var ghost = GameObject.Find("GhostAvatar").transform;
        var ghostRig = GameObject.Find("GhostRig").transform;
        var places = new[] { (ghost, ghost.parent, ghost.GetSiblingIndex()), (ghostRig, ghostRig.parent, ghostRig.GetSiblingIndex()) };
        var group = new GameObject("GhostCopy").transform;
        ghost.SetParent(group, true);
        ghostRig.SetParent(group, true);
        var copy = Object.Instantiate(group.gameObject).transform;
        System.Array.Sort(places, (a, b) => a.Item3.CompareTo(b.Item3));
        foreach (var (t, parent, index) in places)
        {
            t.SetParent(parent, true);
            t.SetSiblingIndex(index);
        }
        Object.DestroyImmediate(group.gameObject);

        var rival = copy.Find("GhostAvatar");
        var rivalRig = copy.Find("GhostRig");
        rival.name = "RivalAvatar";
        rivalRig.name = "RivalRig";
        rivalRig.Find("GhostHead").name = "RivalHead";
        rivalRig.Find("GhostLeft").name = "RivalLeft";
        rivalRig.Find("GhostRight").name = "RivalRight";
        rival.SetParent(null, true);
        rivalRig.SetParent(null, true);
        Object.DestroyImmediate(copy.gameObject);
        return (rival.gameObject, rivalRig);
    }
}
