// Mise en place de la scène pour Addressables (Part 2, Tasks 3-4) :
// GameObject "AssetLoader" avec replis = références directes de la Part 1.
// Lancement : Unity.exe -batchmode -projectPath . -executeMethod FruitNinjaTools.Part2Setup.Run -quit
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FruitNinjaTools
{
    public static class Part2Setup
    {
        const string MainScene = "Assets/Scenes/MainXRScene.unity";

        [MenuItem("Tools/Fruit Ninja/Configurer AssetLoader (Part 2)")]
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            var loader = Object.FindFirstObjectByType<AssetLoader>();
            if (loader == null)
            {
                var go = new GameObject("AssetLoader");
                loader = go.AddComponent<AssetLoader>();
            }

            // Replis : variantes Quest (références directes du GameFX et katana allégé), pour ne
            // rien embarquer de PCVR dans l'APK.
            var fx = Object.FindFirstObjectByType<GameFX>();
            if (fx != null)
            {
                loader.fruitJuiceQuestFallback = fx.fruitJuiceQuest;
                loader.bombExplosionQuestFallback = fx.bombExplosionQuest;
            }
            loader.katanaFallback = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Katanas/Katana_Quest.prefab");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Part2Setup] AssetLoader configuré (replis FX={(fx != null)}, katana={loader.katanaFallback?.name}).");
        }
    }
}