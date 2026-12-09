using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

// Foveated rendering fixe (FFR) sur Quest (cours 1, d12). La feature OpenXR « Foveated Rendering »
// est activée pour Android avec l'API SRP Foveation ; le niveau se règle au runtime, une fois le
// sous-système d'affichage XR démarré, et se réapplique au retour dans l'application. Sans suivi du
// regard : fovéation fixe. Effet non mesurable sans casque.
static class XRFoveation
{
#if UNITY_ANDROID && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Enable()
    {
        Apply();
        Application.focusChanged += focused => { if (focused) Apply(); };
    }

    static void Apply()
    {
        var displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(displays);
        foreach (var display in displays)
        {
            display.foveatedRenderingLevel = 1f;
            display.foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.None;
            Debug.Log($"[XRFoveation] FFR niveau {display.foveatedRenderingLevel} (actif : {display.running})");
        }
        if (displays.Count == 0) Debug.LogWarning("[XRFoveation] Aucun affichage XR : FFR non réglé.");
    }
#endif
}
