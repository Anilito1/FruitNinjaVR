using System.Collections;
using UnityEngine;

// Enregistre un geste : poses de la tête et des contrôleurs, et fermeture des mains, à chaque frame,
// dans le repère du joueur au début de l'enregistrement. Le geste est ensuite lissé, confié au
// GesturePlayer pour un test immédiat et, dans l'éditeur, sauvegardé en asset.
public class GestureRecorder : MonoBehaviour
{
    static readonly int GripLeftId = Animator.StringToHash("GripL");
    static readonly int GripRightId = Animator.StringToHash("GripR");

    [SerializeField] Transform head;              // Main Camera
    [SerializeField] Transform leftController;
    [SerializeField] Transform rightController;
    [SerializeField] Transform floor;             // XR Origin
    [Tooltip("Animator de PlayerAvatar : fermeture des mains (Task 2). Vide : mains ouvertes.")]
    [SerializeField] Animator avatarAnimator;
    [Tooltip("Reçoit le geste enregistré, pour le rejouer tout de suite.")]
    [SerializeField] GesturePlayer player;

    [Header("Enregistrement")]
    [SerializeField] float countdown = 3f;        // s : le temps de se mettre en position
    [SerializeField] float duration = 3f;         // s
    [Tooltip("Lissage a posteriori : demi-largeur de la moyenne glissante centrée, en images (0 : aucun).")]
    [SerializeField, Range(0, 10)] int smoothingHalfWindow = 2;

    Vector3 frameOrigin;          // repère du geste : origine au sol sous la tête…
    Quaternion frameRotation;     // … et orientation du regard, au début de l'enregistrement
    bool recording;

    [ContextMenu("Enregistrer un geste")]
    public void StartRecording()
    {
        if (!recording) StartCoroutine(Record());
    }

    IEnumerator Record()
    {
        recording = true;
        Debug.Log($"Enregistrement dans {countdown:0} s, pendant {duration:0} s.");
        yield return new WaitForSeconds(countdown);

        GestureClip clip = ScriptableObject.CreateInstance<GestureClip>();
        frameOrigin = head.position;
        frameOrigin.y = floor.position.y;
        frameRotation = Quaternion.Euler(0f, AvatarBodyDriver.HeadYaw(head), 0f);
        clip.eyeHeight = head.position.y - floor.position.y;

        float t = 0f;
        while (t <= duration)
        {
            clip.frames.Add(new GestureFrame
            {
                time = t,
                head = ToGesture(head),
                left = ToGesture(leftController),
                right = ToGesture(rightController),
                gripLeft = avatarAnimator != null ? avatarAnimator.GetFloat(GripLeftId) : 0f,
                gripRight = avatarAnimator != null ? avatarAnimator.GetFloat(GripRightId) : 0f,
            });
            yield return null;
            t += Time.deltaTime;
        }

        clip.SmoothPositions(smoothingHalfWindow);
        recording = false;
        Debug.Log($"Geste enregistré : {clip.frames.Count} images, {clip.Duration:0.00} s.");
        if (player != null) player.Clip = clip;
        SaveAsset(clip);
    }

    // Pose dans le monde → pose dans le repère du geste.
    GesturePose ToGesture(Transform t)
    {
        Quaternion inverseFrame = Quaternion.Inverse(frameRotation);
        return new GesturePose
        {
            position = inverseFrame * (t.position - frameOrigin),
            rotation = inverseFrame * t.rotation
        };
    }

    // Dans l'éditeur seulement : le geste devient un asset réutilisable après le Play mode.
    static void SaveAsset(GestureClip clip)
    {
#if UNITY_EDITOR
        const string parent = "Assets/FruitNinja/Avatar";
        const string folder = parent + "/Gestures";
        if (!UnityEditor.AssetDatabase.IsValidFolder(folder))
            UnityEditor.AssetDatabase.CreateFolder(parent, "Gestures");
        string path = UnityEditor.AssetDatabase.GenerateUniqueAssetPath(folder + "/Geste.asset");
        UnityEditor.AssetDatabase.CreateAsset(clip, path);
        UnityEditor.AssetDatabase.SaveAssets();
        Debug.Log("Geste sauvegardé : " + path);
#endif
    }
}
