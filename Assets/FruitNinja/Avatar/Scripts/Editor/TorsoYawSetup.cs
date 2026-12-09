using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Branche TorsoYawSource sur l'avatar du joueur (facultatif Part 4) : mêmes tête et manettes que
// son AvatarBodyDriver, qui lit ensuite le lacet du torse au lieu de celui de la tête.
//   Unity -batchmode -quit -projectPath . -executeMethod TorsoYawSetup.Run -logFile <log>
public static class TorsoYawSetup
{
    const string ScenePath = "Assets/Scenes/InteractionScene.unity";

    [MenuItem("Tools/Fruit Ninja/Brancher le lacet du torse (PlayerAvatar)")]
    public static void Run()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var body = GameObject.Find("PlayerAvatar").GetComponent<AvatarBodyDriver>();
        var driver = new SerializedObject(body);
        if (!body.TryGetComponent(out TorsoYawSource torso)) torso = body.gameObject.AddComponent<TorsoYawSource>();

        var source = new SerializedObject(torso);
        foreach (var field in new[] { "head", "leftController", "rightController" })
            source.FindProperty(field).objectReferenceValue = driver.FindProperty(field).objectReferenceValue;
        source.ApplyModifiedPropertiesWithoutUndo();
        driver.FindProperty("torso").objectReferenceValue = torso;
        driver.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[TorsoYawSetup] {ScenePath} : TorsoYawSource branché sur {body.name}");
    }
}
