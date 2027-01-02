#if UNITY_EDITOR
using System.Reflection;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

/// <summary>
/// Editor only: makes the XR Interaction Simulator behave like a headset while
/// the clipboard menu is up. A real headset doesn't need any of this.
///
/// - The simulator moves the hands with game time, which stands still in the
///   pause menu, so the hands are moved here instead.
/// - Its walking keys move the headset itself, past the locomotion lock, so they
///   are switched off in the menus. Looking around still works.
///
/// Creates itself in Play mode; nothing to set up in the scene.
/// </summary>
[DefaultExecutionOrder(-29999)] // just before the simulator
public class SimulatorMenuSupport : MonoBehaviour
{
    private GameFlow flow;
    private XRInteractionSimulator simulator;
    private Vector3 normalSpeed;
    private FieldInfo leftState;
    private FieldInfo rightState;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        var helper = new GameObject("SimulatorMenuSupport");
        helper.hideFlags = HideFlags.HideInHierarchy;
        helper.AddComponent<SimulatorMenuSupport>();
        DontDestroyOnLoad(helper);
    }

    private void Update()
    {
        if (!FindSimulator())
            return;

        // A restart loads a new one.
        if (flow == null)
            flow = FindFirstObjectByType<GameFlow>();

        bool menuUp = flow != null && flow.State != GameFlow.FlowState.Playing;
        bool movesHead = simulator.manipulatingFPS || simulator.manipulatingHMD;
        Vector3 speed = menuUp && movesHead ? Vector3.zero : normalSpeed;

        simulator.translateXSpeed = speed.x;
        simulator.translateYSpeed = speed.y;
        simulator.translateZSpeed = speed.z;

        if (menuUp && !movesHead && Time.timeScale == 0f)
            MoveHands();
    }

    private bool FindSimulator()
    {
        if (simulator != null)
            return true;

        simulator = XRInteractionSimulator.instance;

        if (simulator == null)
            return false;

        normalSpeed = new Vector3(simulator.translateXSpeed, simulator.translateYSpeed, simulator.translateZSpeed);

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        leftState = typeof(XRInteractionSimulator).GetField("m_LeftControllerState", flags);
        rightState = typeof(XRInteractionSimulator).GetField("m_RightControllerState", flags);
        return true;
    }

    private void MoveHands()
    {
        Camera view = Camera.main;

        // The fields are private: a toolkit update may rename them.
        if (view == null || leftState == null || rightState == null)
            return;

        Vector3 input = Vector3.Scale(normalSpeed, new Vector3(
            simulator.translateXInput.ReadValue(),
            simulator.translateYInput.ReadValue(),
            simulator.translateZInput.ReadValue()));

        if (input == Vector3.zero)
            return;

        Transform head = view.transform;
        Quaternion level = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
        Vector3 move = level * input * (simulator.bodyTranslateMultiplier * Mathf.Min(Time.unscaledDeltaTime, 0.05f));

        if (head.parent != null)
            move = Quaternion.Inverse(head.parent.rotation) * move;

        if (simulator.manipulatingLeftController)
            Move(leftState, move);

        if (simulator.manipulatingRightController)
            Move(rightState, move);
    }

    private void Move(FieldInfo field, Vector3 move)
    {
        var state = (XRSimulatedControllerState)field.GetValue(simulator);
        state.devicePosition += move;
        field.SetValue(simulator, state);
    }
}
#endif
