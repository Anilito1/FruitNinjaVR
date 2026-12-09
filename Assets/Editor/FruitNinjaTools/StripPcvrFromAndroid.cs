// Filet de sécurité du build Android : une référence de scène vers un asset PCVR (variantes
// directes du GameFX de la Part 1, par exemple) suffirait à l'embarquer dans l'APK. Dans la copie
// de scène que traite le build, ces références sont vidées et journalisées. Le PCVR passe par
// Addressables ; sur Quest, le contenu de base et la variante Quest suffisent.
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FruitNinjaTools
{
    public class StripPcvrFromAndroid : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.Android) return; // Play Mode, autres cibles
            int stripped = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var component in root.GetComponentsInChildren<Component>(true))
                {
                    if (component == null) continue;
                    var serialized = new SerializedObject(component);
                    var property = serialized.GetIterator();
                    while (property.Next(true))
                    {
                        if (property.propertyType != SerializedPropertyType.ObjectReference || property.objectReferenceValue == null) continue;
                        if (property.objectReferenceValue is Avatar) continue; // squelette humanoïde, commun aux deux variantes
                        string path = AssetDatabase.GetAssetPath(property.objectReferenceValue);
                        if (!BuildTools.IsPcvrOnly(path)) continue;
                        Debug.Log($"[StripPcvrFromAndroid] {scene.name} : {component.name}.{component.GetType().Name}.{property.propertyPath} ({path}) retiré");
                        property.objectReferenceValue = null;
                        stripped++;
                    }
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
            if (stripped > 0) Debug.Log($"[StripPcvrFromAndroid] {scene.name} : {stripped} référence(s) PCVR retirée(s) de l'APK");
        }
    }
}
