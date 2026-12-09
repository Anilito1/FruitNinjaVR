// Monte la scène DemoTools (absente de l'APK, chargée en additif par SceneBootstrap) : le directeur
// des démos et le XR Device Simulator (sample XRI) qu'il coupe pendant les démos scriptées.
//   Unity -batchmode -quit -projectPath . -executeMethod FruitNinjaTools.DemoSetup.Run -logFile <log>
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FruitNinjaTools
{
    public static class DemoSetup
    {
        const string ScenePath = "Assets/Scenes/DemoTools.unity";
        const string SimulatorPath = "Assets/Samples/XR Interaction Toolkit/3.0.8/XR Device Simulator/XR Device Simulator.prefab";

        [MenuItem("Tools/Fruit Ninja/Démo : monter la scène DemoTools")]
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects()) Object.DestroyImmediate(root);

            var simulator = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SimulatorPath), scene);
            simulator.SetActive(false); // activé par DemoDirector seulement sans casque réel
            var director = new GameObject("Demo Director").AddComponent<DemoDirector>();
            var serialized = new SerializedObject(director);
            serialized.FindProperty("deviceSimulator").objectReferenceValue = simulator;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[DemoSetup] {ScenePath} : Demo Director + {simulator.name}");
        }
    }
}
