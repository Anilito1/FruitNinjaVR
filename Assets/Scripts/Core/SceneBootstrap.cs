using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Additive Scene Loading (cours 1, d27). MainXRScene, première scène du build, porte les
// managers et charge les autres scènes en additif :
//   EnvironmentScene : dojo, lumière, volume ; scène active (skybox, ambiance, lightmaps) ;
//   InteractionScene : rig XR, avatars, ghost, UI (le groupe joueur reste entier, ses
//                      références sérialisées ne traversent pas de scène) ;
//   DemoTools        : outils de démo, chargée seulement si le build la contient (pas l'APK).
// Une scène déjà ouverte dans l'éditeur n'est pas rechargée.
[DefaultExecutionOrder(-1000)]
public class SceneBootstrap : MonoBehaviour
{
    public const string EnvironmentScene = "EnvironmentScene";
    public const string InteractionScene = "InteractionScene";
    public const string DemoToolsScene = "DemoTools";

    static SceneBootstrap instance;
    bool ready;

    // Vrai quand toutes les scènes sont chargées. Sans bootstrap (scène de test isolée) : vrai.
    public static bool ScenesReady => instance == null || instance.ready;

    void Awake()
    {
        instance = this;
    }

    IEnumerator Start()
    {
        var loads = new List<AsyncOperation>();
        Load(EnvironmentScene, loads);
        Load(InteractionScene, loads);
        if (Application.CanStreamedLevelBeLoaded(DemoToolsScene)) Load(DemoToolsScene, loads); // absente de l'APK
        foreach (var op in loads) yield return op;

        // Une scène absente du build ne bloque pas le jeu : erreur journalisée, jeu lancé.
        var environment = SceneManager.GetSceneByName(EnvironmentScene);
        if (environment.isLoaded) SceneManager.SetActiveScene(environment);
        ready = true;

        var names = new string[SceneManager.sceneCount];
        for (int i = 0; i < names.Length; i++) names[i] = SceneManager.GetSceneAt(i).name;
        Debug.Log($"[SceneBootstrap] Scènes chargées : {string.Join(", ", names)} ; active : {SceneManager.GetActiveScene().name}");
    }

    static void Load(string scene, List<AsyncOperation> loads)
    {
        if (SceneManager.GetSceneByName(scene).isLoaded) return;
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogError($"[SceneBootstrap] Scène {scene} absente du build.");
            return;
        }
        loads.Add(SceneManager.LoadSceneAsync(scene, LoadSceneMode.Additive));
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}
