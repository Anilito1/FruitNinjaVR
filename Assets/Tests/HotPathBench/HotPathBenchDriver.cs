#if UNITY_EDITOR
using Unity.Profiling;
using UnityEngine;

// Pilote runtime du banc des chemins chauds (Editor/HotPathBench) : pose à chaque frame de
// partie un marqueur vide « HotPathBench.InGame », que le script éditeur cherche dans les
// données du Profiler pour ne compter que les frames de jeu (ni chargement, ni menu).
public class HotPathBenchDriver : MonoBehaviour
{
    public const string InGameMarkerName = "HotPathBench.InGame";
    static readonly ProfilerMarker InGameMarker = new ProfilerMarker(InGameMarkerName);

    void Update()
    {
        var gm = GameManager.Instance;
        if (gm == null || !gm.IsGameRunning()) return;
        InGameMarker.Begin();
        InGameMarker.End();
    }
}
#endif
