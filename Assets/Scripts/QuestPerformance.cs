using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Quest frame-rate helpers applied once XR is running: fixed foveated
/// rendering (the edges of the view are rendered at lower resolution,
/// where the lenses blur them anyway). Needs the OpenXR "Foveated
/// Rendering" feature enabled for Android. Does nothing in the editor
/// without a headset.
/// </summary>
[DisallowMultipleComponent]
public class QuestPerformance : MonoBehaviour
{
    [Tooltip("0 = off, 1 = strongest. Around 0.5-0.75 is hard to notice on Quest.")]
    [SerializeField, Range(0f, 1f)] private float foveationLevel = 0.75f;

    [Tooltip("Let the runtime use eye tracking for foveation where the headset has it.")]
    [SerializeField] private bool allowEyeTrackedFoveation = true;

    [SerializeField] private bool enableDebugLogs = true;

    private readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();

    private bool applied;

    private void Update()
    {
        // The display subsystem may start a few frames after the scene.
        if (applied)
            return;

        // No headset (e.g. the editor simulator): stop looking.
        if (Time.unscaledTime > 20f)
        {
            applied = true;
            return;
        }

        SubsystemManager.GetSubsystems(displays);

        foreach (XRDisplaySubsystem display in displays)
        {
            if (!display.running)
                continue;

            display.foveatedRenderingFlags = allowEyeTrackedFoveation
                ? XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed
                : XRDisplaySubsystem.FoveatedRenderingFlags.None;

            display.foveatedRenderingLevel = foveationLevel;
            applied = true;

            if (enableDebugLogs)
                Debug.Log($"[QuestPerformance] Foveated rendering level set to {foveationLevel}.", this);
        }
    }
}
