#if UNITY_EDITOR
using Unity.Profiling;
using UnityEngine;

// Pilote runtime du banc des chemins chauds (Editor/HotPathBench). Il pose à chaque frame de
// partie un marqueur vide « HotPathBench.InGame », que le script éditeur cherche dans les
// données du Profiler pour ne compter que les frames de jeu (ni chargement, ni menu). Pendant
// le bullet-time (A4), il pose aussi « HotPathBench.BulletTime ».
// Test de pause (PauseFrames > 0) : au premier ralenti, il met le jeu en pause pendant
// PauseFrames frames, puis reprend. Il journalise ce que la pause a figé, et l'état du temps une
// fois le ralenti terminé.
public class HotPathBenchDriver : MonoBehaviour
{
    public const string InGameMarkerName = "HotPathBench.InGame";
    public const string BulletTimeMarkerName = "HotPathBench.BulletTime";
    static readonly ProfilerMarker InGameMarker = new ProfilerMarker(InGameMarkerName);
    static readonly ProfilerMarker BulletTimeMarker = new ProfilerMarker(BulletTimeMarkerName);

    public static int PauseFrames;

    float baseFixedDeltaTime;
    int pauseLeft = -1;
    bool pauseDone, checkAfter;
    float timeBefore, timerBefore, scaleBefore;
    int scoreBefore, activeBefore;
    int scaleChanged, timeChanged, timerChanged, scoreChanged, activeChanged;

    void Awake()
    {
        baseFixedDeltaTime = Time.fixedDeltaTime;
    }

    void Update()
    {
        var gm = GameManager.Instance;
        if (gm == null || !gm.IsGameRunning()) return;
        InGameMarker.Begin();
        InGameMarker.End();
        var bulletTime = gm.BulletTime;
        if (bulletTime.Active)
        {
            BulletTimeMarker.Begin();
            BulletTimeMarker.End();
        }
        if (PauseFrames > 0) PauseTest(gm, bulletTime);
    }

    void PauseTest(GameManager gm, BulletTime bulletTime)
    {
        var pools = PoolManager.Instance;
        if (!pauseDone && pauseLeft < 0 && bulletTime.Active && bulletTime.Scale < 1f)
        {
            scaleBefore = bulletTime.Scale;
            gm.SetPaused(true);
            pauseLeft = PauseFrames;
            return;
        }
        if (pauseLeft > 0)
        {
            // Référence prise à la 1re frame en pause : la frame du SetPaused a encore avancé le
            // minuteur (sa coroutine passe après cet Update).
            if (pauseLeft == PauseFrames)
            {
                timeBefore = Time.time;
                timerBefore = gm.GetTimeRemaining();
                scoreBefore = gm.GetCurrentScore();
                activeBefore = pools.CurrentActiveObjects;
            }
            if (Time.timeScale != 0f) scaleChanged++;
            if (Time.time != timeBefore) timeChanged++;
            if (gm.GetTimeRemaining() != timerBefore) timerChanged++;
            if (gm.GetCurrentScore() != scoreBefore) scoreChanged++;
            if (pools.CurrentActiveObjects != activeBefore) activeChanged++;
            if (--pauseLeft > 0) return;
            gm.SetPaused(false);
            pauseDone = checkAfter = true;
            Debug.Log($"[HotPathBench] pause: frames={PauseFrames} frames_ou_change: timeScale={scaleChanged} time={timeChanged} " +
                      $"minuteur={timerChanged} score={scoreChanged} objets_actifs={activeChanged} " +
                      $"ralenti_avant={scaleBefore:F3} ralenti_apres={bulletTime.Scale:F3} timeScale_repris={Time.timeScale:F3} " +
                      $"fixedDeltaTime_repris={Time.fixedDeltaTime:F5}");
            return;
        }
        if (checkAfter && !bulletTime.Active)
        {
            checkAfter = false;
            Debug.Log($"[HotPathBench] fin_ralenti: timeScale={Time.timeScale:F3} fixedDeltaTime={Time.fixedDeltaTime:F5} " +
                      $"base={baseFixedDeltaTime:F5}");
        }
    }
}
#endif
