using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using InputTrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;
using LegacyTrackedPoseDriver = UnityEngine.SpatialTracking.TrackedPoseDriver;

// Casque et manettes simulés (méthode de la Part 4) : les devices XRSimulatedHMD et XRSimulatedController
// de l'XR Interaction Toolkit, ceux que crée le XR Device Simulator, pilotés par script avec
// InputState.Change. Les poses sont données dans le repère du joueur : sol sous le rig, x à droite,
// z devant. Les sabres, l'IK de l'avatar et les prises (action XRI « Select Value ») suivent ces
// devices par le vrai chemin du jeu.
public class DemoRig
{
    public Transform Head { get; }
    public Transform Left { get; }
    public Transform Right { get; }
    public Transform Origin { get; }

    readonly XRSimulatedHMD hmd;
    readonly XRSimulatedController leftDevice, rightDevice;
    readonly Vector3 leftBlade, rightBlade;
    readonly InputSettings projectSettings;   // centre de la lame dans le repère de la manette

    Vector3 headPos = new Vector3(0f, 1.65f, 0f);
    Quaternion headRot = Quaternion.identity;
    Pose leftPose, rightPose;
    float leftGrip, rightGrip;

    public DemoRig()
    {
        Head = Camera.main.transform;
        Left = GameObject.Find("Left Controller").transform;
        Right = GameObject.Find("Right Controller").transform;
        Origin = GameObject.Find("XRRig").transform;
        UseInputSystemTracking();
        // Sans focus (batchmode, fenêtre en arrière-plan), l'Input System couperait les devices XR :
        // réglage changé sur une copie, l'asset du projet reste intact.
        // Réglages d'origine remis par Dispose.
        projectSettings = InputSystem.settings;
        var settings = Object.Instantiate(projectSettings);
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings = settings;

        hmd = InputSystem.AddDevice<XRSimulatedHMD>();
        leftDevice = AddController(CommonUsages.LeftHand);
        rightDevice = AddController(CommonUsages.RightHand);
        leftBlade = BladeCenter(Left);
        rightBlade = BladeCenter(Right);
        Guard();
    }

    public void Dispose()
    {
        var copy = InputSystem.settings;
        InputSystem.settings = projectSettings;
        Object.Destroy(copy);
        InputSystem.RemoveDevice(hmd);
        InputSystem.RemoveDevice(leftDevice);
        InputSystem.RemoveDevice(rightDevice);
    }

    // Repère du joueur → monde.
    public Vector3 World(Vector3 body) => Origin.position + Origin.rotation * body;
    public Quaternion World(Quaternion body) => Origin.rotation * body;
    public Vector3 Body(Vector3 world) => Quaternion.Inverse(Origin.rotation) * (world - Origin.position);

    public void SetHead(Vector3 body, Quaternion rotation)
    {
        headPos = body;
        headRot = rotation;
    }

    public void SetHand(bool left, Vector3 body, Quaternion rotation, float grip = 1f)
    {
        if (left) { leftPose = new Pose(body, rotation); leftGrip = grip; }
        else { rightPose = new Pose(body, rotation); rightGrip = grip; }
    }

    // Place la manette pour que le centre de la lame soit en `body`, lame orientée selon `rotation`.
    public void SetBlade(bool left, Vector3 body, Quaternion rotation, float grip = 1f) =>
        SetHand(left, body - rotation * (left ? leftBlade : rightBlade), rotation, grip);

    // Garde : sabres tenus près du corps, pointe vers le haut, hors de la zone de jeu des démos (z > 0,65 m).
    public void Guard(float grip = 1f)
    {
        SetHead(new Vector3(0f, 1.65f, 0f), Quaternion.identity);
        var rotation = Quaternion.Euler(-60f, 0f, 0f);
        SetHand(true, new Vector3(-0.25f, 1.0f, 0.2f), rotation, grip);
        SetHand(false, new Vector3(0.25f, 1.0f, 0.2f), rotation, grip);
    }

    // Lame pointée vers `direction` (repère du joueur), tranchant perpendiculaire au plan vertical.
    public Quaternion BladeTowards(bool left, Vector3 direction)
    {
        var axis = BladeAxis(left ? Left : Right);
        return Quaternion.FromToRotation(axis, direction.normalized);
    }

    // Écrit les poses dans les devices, à chaque image avant les TrackedPoseDriver (comme le
    // XR Device Simulator, dans Update : un InputState.Change fait pendant une mise à jour éditeur
    // de l'Input System n'atteindrait pas le Play Mode).
    public void Push()
    {
        var hmdState = new XRSimulatedHMDState();
        hmdState.centerEyePosition = hmdState.devicePosition = Local(Head, World(headPos));
        hmdState.centerEyeRotation = hmdState.deviceRotation = LocalRotation(Head, World(headRot));
        hmdState.isTracked = true;
        hmdState.trackingState = 3;
        InputState.Change(hmd, hmdState);
        InputState.Change(leftDevice, ControllerState(Left, leftPose, leftGrip));
        InputState.Change(rightDevice, ControllerState(Right, rightPose, rightGrip));
    }

    XRSimulatedControllerState ControllerState(Transform target, Pose pose, float grip)
    {
        var state = new XRSimulatedControllerState();
        state.devicePosition = Local(target, World(pose.position));
        state.deviceRotation = LocalRotation(target, World(pose.rotation));
        state.grip = grip;
        state.isTracked = true;
        state.trackingState = 3;
        return grip > 0.5f ? state.WithButton(ControllerButton.GripButton) : state;
    }

    static Vector3 Local(Transform target, Vector3 world) => target.parent.InverseTransformPoint(world);
    static Quaternion LocalRotation(Transform target, Quaternion world) => Quaternion.Inverse(target.parent.rotation) * world;

    static XRSimulatedController AddController(string usage)
    {
        var device = InputSystem.AddDevice<XRSimulatedController>();
        InputSystem.SetDeviceUsage(device, usage);
        return device;
    }

    // Le rig suit la tête et les manettes par des TrackedPoseDriver legacy (nœuds XR), qui ne lisent
    // pas les devices Input System (ni ceux du XR Device Simulator) : dans la démo, ils sont remplacés.
    public static void UseInputSystemTracking()
    {
        UseInputSystemPose(Camera.main.transform, "<XRHMD>/centerEyePosition", "<XRHMD>/centerEyeRotation");
        UseInputSystemPose(GameObject.Find("Left Controller").transform, "<XRController>{LeftHand}/devicePosition", "<XRController>{LeftHand}/deviceRotation");
        UseInputSystemPose(GameObject.Find("Right Controller").transform, "<XRController>{RightHand}/devicePosition", "<XRController>{RightHand}/deviceRotation");
    }

    static void UseInputSystemPose(Transform target, string position, string rotation)
    {
        if (target.TryGetComponent(out LegacyTrackedPoseDriver legacy)) legacy.enabled = false;
        if (target.TryGetComponent(out InputTrackedPoseDriver _)) return;
        var driver = target.gameObject.AddComponent<InputTrackedPoseDriver>();
        driver.ignoreTrackingState = true;
        driver.positionInput = new InputActionProperty(new InputAction(target.name + " position", binding: position));
        driver.rotationInput = new InputActionProperty(new InputAction(target.name + " rotation", binding: rotation));
        driver.positionInput.action.Enable();
        driver.rotationInput.action.Enable();
    }

    // Collider de la lame : le plus long des colliders du KatanaSlicer porté par la manette.
    static Collider Blade(Transform controller) =>
        controller.GetComponentInChildren<KatanaSlicer>(true).GetComponentsInChildren<Collider>(true)
            .OrderByDescending(c => c.bounds.size.sqrMagnitude).First();

    static Vector3 BladeCenter(Transform controller) =>
        Quaternion.Inverse(controller.rotation) * (Blade(controller).bounds.center - controller.position);

    // Axe de la lame dans le repère de la manette : de la poignée (manette) vers le centre de la lame.
    Vector3 BladeAxis(Transform controller) => (controller == Left ? leftBlade : rightBlade).normalized;
}
