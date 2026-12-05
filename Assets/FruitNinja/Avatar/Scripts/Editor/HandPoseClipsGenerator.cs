using UnityEditor;
using UnityEngine;

// Crée les clips humanoïdes de la Part 4 : Hand_Open et Hand_Grip, pour les deux mains.
// Menu : Tools > Fruit Ninja > Créer les clips de main. Relancer la commande met les clips à jour
// sans casser les références de l'Animator Controller.
//
// Les valeurs sont des « muscles » humanoïdes, entre -1 et 1 :
//   doigts, « Stretched » : 1 = doigt tendu, -1 = doigt replié ; « Spread » : écartement des doigts.
// Si un clip produit l'effet inverse sur votre avatar, changez le signe de la constante et relancez.
// Ce script doit se trouver dans un dossier nommé Editor.
public static class HandPoseClipsGenerator
{
    const string Folder = "Assets/FruitNinja/Avatar/Animations";

    // Main ouverte et détendue
    const float OpenFingers = 0.6f;
    const float OpenThumb = 0.5f;
    // Main refermée sur un manche
    const float GripFingers = -0.7f;
    const float GripThumb = -0.3f;

    static readonly string[] Sides = { "Left", "Right" };
    static readonly string[] Fingers = { "Thumb", "Index", "Middle", "Ring", "Little" };

    [MenuItem("Tools/Fruit Ninja/Créer les clips de main")]
    public static void CreateClips()
    {
        EnsureFolder(Folder);
        Save(HandPose("Hand_Open", OpenFingers, OpenThumb));
        Save(HandPose("Hand_Grip", GripFingers, GripThumb));
        AssetDatabase.SaveAssets();
        Debug.Log("Clips Hand_Open et Hand_Grip créés dans " + Folder);
    }

    static AnimationClip HandPose(string name, float fingers, float thumb)
    {
        var clip = new AnimationClip { name = name, frameRate = 30f };
        foreach (string side in Sides)
        {
            foreach (string finger in Fingers)
            {
                float value = finger == "Thumb" ? thumb : fingers;
                // Nom de propriété d'un clip : « LeftHand.Index.1 Stretched », « LeftHand.Index.Spread »…
                string prefix = side + "Hand." + finger + ".";
                for (int joint = 1; joint <= 3; joint++)
                    SetCurve(clip, prefix + joint + " Stretched", AnimationCurve.Constant(0f, 1f, value));
                SetCurve(clip, prefix + "Spread", AnimationCurve.Constant(0f, 1f, 0f));
            }
        }
        SetLoop(clip, true);
        return clip;
    }

    static void SetCurve(AnimationClip clip, string muscle, AnimationCurve curve)
    {
        // Les muscles humanoïdes sont des propriétés de l'Animator, portées par la racine (chemin vide).
        var binding = EditorCurveBinding.FloatCurve(string.Empty, typeof(Animator), muscle);
        AnimationUtility.SetEditorCurve(clip, binding, curve);
    }

    static void SetLoop(AnimationClip clip, bool loop)
    {
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
    }

    static void Save(AnimationClip clip)
    {
        string path = Folder + "/" + clip.name + ".anim";
        var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(clip, path);
            return;
        }
        // Mise à jour en place : le GUID, donc les références de l'Animator Controller, sont conservés.
        EditorUtility.CopySerialized(clip, existing);
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(clip);
    }

    static void EnsureFolder(string path)
    {
        string[] parts = path.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
