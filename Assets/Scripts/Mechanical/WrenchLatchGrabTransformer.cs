
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

[DisallowMultipleComponent]
public class WrenchLatchGrabTransformer : XRBaseGrabTransformer
{
    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    [SerializeField] private WrenchController wrenchController;

    // =========================================================
    // RUNTIME STATE
    // =========================================================

    private WrenchRepairPoint currentRepairPoint;

    private Vector3 localAlignmentPosition;
    private Vector3 localProbePosition;

    private Quaternion baseRootRotation;

    private Vector3 boltAxis;
    private Vector3 previousProbeDirection;

    private float accumulatedAngle;

    private bool initialized;
    private bool ignoreFirstAngleSample;

    private int lastProcessedFrame = -1;

    public float AccumulatedAngle => accumulatedAngle;

    // =========================================================
    // XRI REGISTRATION
    // =========================================================

    // This transformer is explicitly assigned in the XRGrabInteractable
    // list, so it must not register itself a second time.
    protected override XRBaseGrabTransformer.RegistrationMode registrationMode =>
        XRBaseGrabTransformer.RegistrationMode.None;

    public override bool canProcess =>
        wrenchController != null &&
        wrenchController.IsLatched &&
        currentRepairPoint != null &&
        initialized;

    // =========================================================
    // LATCH INITIALIZATION
    // =========================================================

    public bool BeginLatch(WrenchRepairPoint repairPoint)
    {
        if (wrenchController == null ||
            repairPoint == null ||
            repairPoint.WrenchSocket == null)
        {
            Debug.LogError(
                "[WrenchLatchGrabTransformer] Missing required references!",
                this
            );

            return false;
        }

        Transform root = wrenchController.transform;

        Transform alignment = wrenchController.WrenchHeadAlignment;
        Transform probe = wrenchController.RotationProbe;
        Transform socket = repairPoint.WrenchSocket;

        // Store the helper positions relative to the wrench root.
        localAlignmentPosition = root.InverseTransformPoint(
            alignment.position
        );

        localProbePosition = root.InverseTransformPoint(
            probe.position
        );

        // Store the alignment's local rotation.
        Quaternion localAlignmentRotation =
            Quaternion.Inverse(root.rotation) * alignment.rotation;

        // Calculate the rotation needed to align the wrench with the socket.
        baseRootRotation =
            socket.rotation * Quaternion.Inverse(localAlignmentRotation);

        // The bolt axis is the socket's local +Z direction.
        boltAxis = socket.forward.normalized;

        // Calculate where the wrench root must be to keep
        // WrenchHeadAlignment exactly at the socket.
        Vector3 worldScale = root.lossyScale;

        Vector3 alignmentOffset = Vector3.Scale(
            localAlignmentPosition,
            worldScale
        );

        Vector3 baseRootPosition =
            socket.position - baseRootRotation * alignmentOffset;

        // Determine the initial position of the handle probe.
        Vector3 initialProbePosition =
            baseRootPosition +
            baseRootRotation * Vector3.Scale(localProbePosition, worldScale);

        Vector3 initialDirection = Vector3.ProjectOnPlane(
            initialProbePosition - socket.position,
            boltAxis
        );

        if (initialDirection.sqrMagnitude < 0.0001f)
        {
            Debug.LogError(
                "[WrenchLatchGrabTransformer] RotationProbe is too close to the bolt axis!",
                this
            );

            return false;
        }

        previousProbeDirection = initialDirection.normalized;

        currentRepairPoint = repairPoint;

        accumulatedAngle = 0f;

        // The first free pose after latching is used only to establish
        // the controller's current angular direction.
        ignoreFirstAngleSample = true;

        lastProcessedFrame = -1;

        initialized = true;

        return true;
    }

    // =========================================================
    // LATCH CLEANUP
    // =========================================================

    public void EndLatch()
    {
        currentRepairPoint = null;

        accumulatedAngle = 0f;

        initialized = false;

        ignoreFirstAngleSample = false;

        lastProcessedFrame = -1;
    }

    // =========================================================
    // GRAB TRANSFORMER
    // =========================================================

    public override void Process(
        XRGrabInteractable grabInteractable,
        XRInteractionUpdateOrder.UpdatePhase updatePhase,
        ref Pose targetPose,
        ref Vector3 localScale)
    {
        if (!canProcess)
            return;

        Transform socket = currentRepairPoint.WrenchSocket;

        Vector3 worldScale = localScale;

        if (wrenchController.transform.parent != null)
        {
            worldScale = Vector3.Scale(
                wrenchController.transform.parent.lossyScale,
                localScale
            );
        }

        // Read hand-driven movement once per dynamic update.
        if (updatePhase == XRInteractionUpdateOrder.UpdatePhase.Dynamic &&
            lastProcessedFrame != Time.frameCount)
        {
            lastProcessedFrame = Time.frameCount;

            // Paused: don't turn the bolt, and measure from the hand's new position afterwards.
            if (Time.timeScale == 0f)
                ignoreFirstAngleSample = true;
            else
                UpdateWrenchRotation(targetPose, worldScale);
        }

        // Rotate the wrench around the bolt's axis.
        Quaternion targetRotation =
            Quaternion.AngleAxis(accumulatedAngle, boltAxis) *
            baseRootRotation;

        // Keep WrenchHeadAlignment fixed to WrenchSocket.
        Vector3 alignmentOffset = Vector3.Scale(
            localAlignmentPosition,
            worldScale
        );

        targetPose.rotation = targetRotation;

        targetPose.position =
            socket.position - targetRotation * alignmentOffset;
    }

    // =========================================================
    // ROTATION TRACKING
    // =========================================================

    private void UpdateWrenchRotation(
        Pose targetPose,
        Vector3 worldScale)
    {
        Vector3 probePosition =
            targetPose.position +
            targetPose.rotation * Vector3.Scale(
                localProbePosition,
                worldScale
            );

        // Only measure movement around the bolt axis.
        Vector3 projectedDirection = Vector3.ProjectOnPlane(
            probePosition - currentRepairPoint.WrenchSocket.position,
            boltAxis
        );

        if (projectedDirection.sqrMagnitude < 0.0001f)
            return;

        projectedDirection.Normalize();

        // Establish the baseline after the initial snap.
        if (ignoreFirstAngleSample)
        {
            previousProbeDirection = projectedDirection;
            ignoreFirstAngleSample = false;
            return;
        }

        // Calculate the signed angular movement.
        float angleDelta = Vector3.SignedAngle(
            previousProbeDirection,
            projectedDirection,
            boltAxis
        );

        previousProbeDirection = projectedDirection;

        if (Mathf.Approximately(angleDelta, 0f))
            return;

        accumulatedAngle += angleDelta;

        // Rotate the bolt visual by the same amount.
        currentRepairPoint.ApplyWrenchRotation(
            angleDelta,
            boltAxis
        );
    }
}
