
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DisallowMultipleComponent]
[RequireComponent(typeof(XRGrabInteractable))]
public class WrenchController : MonoBehaviour
{
    [System.Serializable]
    public class WrenchEvent : UnityEvent { }

    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    [SerializeField] private XRGrabInteractable wrenchInteractable;

    [SerializeField] private Transform gripPoint;

    [SerializeField] private Transform wrenchHeadAlignment;

    [SerializeField] private Transform rotationProbe;

    [SerializeField] private WrenchLatchGrabTransformer latchTransformer;

    // =========================================================
    // UNLATCHING SETTINGS
    // =========================================================

    [Header("Unlatching Settings")]
    [Tooltip("Allow the player to pull the wrench away from the bolt.")]
    [SerializeField] private bool allowPullToUnlatch = true;

    [Tooltip("Distance the player's hand must move away from the grip point.")]
    [SerializeField, Min(0.01f)]
    private float pullOffDistance = 0.18f;

    // =========================================================
    // EVENTS
    // =========================================================

    [Header("Events")]
    [SerializeField] private WrenchEvent onWrenchLatched = new WrenchEvent();

    [SerializeField] private WrenchEvent onWrenchUnlatched = new WrenchEvent();

    // =========================================================
    // DEBUG
    // =========================================================

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private bool isLatched;

    [SerializeField] private float currentHandDistance;

    private WrenchRepairPoint currentRepairPoint;

    // =========================================================
    // PUBLIC PROPERTIES
    // =========================================================

    public bool IsHeld =>
        wrenchInteractable != null &&
        wrenchInteractable.isSelected;

    public bool IsLatched => isLatched;

    public WrenchRepairPoint CurrentRepairPoint =>
        currentRepairPoint;

    public Transform WrenchHeadAlignment =>
        wrenchHeadAlignment;

    public Transform RotationProbe =>
        rotationProbe;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        if (wrenchInteractable == null)
            wrenchInteractable = GetComponent<XRGrabInteractable>();

        if (latchTransformer == null)
            latchTransformer = GetComponent<WrenchLatchGrabTransformer>();

        if (gripPoint == null ||
            wrenchHeadAlignment == null ||
            rotationProbe == null ||
            latchTransformer == null)
        {
            Debug.LogError(
                "[WrenchController] One or more references are missing!",
                this
            );

            enabled = false;
        }
    }

    // =========================================================
    // UPDATE
    // =========================================================

    private void Update()
    {
        // Paused: stay on the bolt wherever the hand goes.
        if (!isLatched || Time.timeScale == 0f)
            return;

        if (currentRepairPoint == null ||
            wrenchInteractable == null ||
            !wrenchInteractable.isSelected)
        {
            Unlatch();
            return;
        }

        // Automatically release the wrench when a fault-managed
        // bolt has reached its fully tightened position.
        if (currentRepairPoint.IsFullyTightened)
        {
            if (enableDebugLogs)
            {
                Debug.Log(
                    "[WrenchController] Bolt fully tightened. " +
                    "Automatically releasing the wrench.",
                    this
                );
            }

            Unlatch();
            return;
        }

        if (!allowPullToUnlatch)
            return;

        // Find the actual hand/controller attachment point.
        var interactor = wrenchInteractable.firstInteractorSelecting;

        if (interactor == null)
            return;

        Transform handAttach = interactor.GetAttachTransform(
            wrenchInteractable
        );

        if (handAttach == null)
            return;

        currentHandDistance = Vector3.Distance(
            handAttach.position,
            gripPoint.position
        );

        // Pulling sufficiently far away releases the wrench.
        if (currentHandDistance >= pullOffDistance)
        {
            if (enableDebugLogs)
            {
                Debug.Log(
                    "[WrenchController] Wrench pulled away from bolt.",
                    this
                );
            }

            Unlatch();
        }
    }

    // =========================================================
    // LATCHING
    // =========================================================

    public bool TryLatch(WrenchRepairPoint repairPoint)
    {
        if (!IsHeld ||
            isLatched ||
            repairPoint == null ||
            !repairPoint.CanAcceptWrench ||
            repairPoint.WrenchSocket == null)
        {
            return false;
        }

        // Check the position of the wrench head.
        float distance = Vector3.Distance(
            wrenchHeadAlignment.position,
            repairPoint.WrenchSocket.position
        );

        if (distance > repairPoint.MaximumEngagementDistance)
            return false;

        // Check the orientation of the wrench.
        float angle = Quaternion.Angle(
            wrenchHeadAlignment.rotation,
            repairPoint.WrenchSocket.rotation
        );

        if (angle > repairPoint.MaximumAlignmentAngle)
            return false;

        // Reserve the repair point.
        if (!repairPoint.TryOccupy(this))
            return false;

        // Prepare the custom grab transformer.
        if (!latchTransformer.BeginLatch(repairPoint))
        {
            repairPoint.Release(this);
            return false;
        }

        currentRepairPoint = repairPoint;

        isLatched = true;

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[WrenchController] Latched onto {repairPoint.name}. " +
                $"Position error: {distance:F3} m. " +
                $"Alignment error: {angle:F1} degrees.",
                this
            );
        }

        onWrenchLatched?.Invoke();

        return true;
    }

    // =========================================================
    // UNLATCHING
    // =========================================================

    public void Unlatch()
    {
        if (!isLatched)
            return;

        WrenchRepairPoint previousRepairPoint = currentRepairPoint;

        isLatched = false;

        currentRepairPoint = null;

        latchTransformer.EndLatch();

        if (previousRepairPoint != null)
            previousRepairPoint.Release(this);

        if (enableDebugLogs)
        {
            Debug.Log(
                "[WrenchController] Wrench unlatched.",
                this
            );
        }

        onWrenchUnlatched?.Invoke();
    }

    // =========================================================
    // CLEANUP
    // =========================================================

    private void OnDisable()
    {
        if (isLatched)
            Unlatch();
    }

    // =========================================================
    // INSPECTOR VALIDATION
    // =========================================================

    private void OnValidate()
    {
        pullOffDistance = Mathf.Max(
            0.01f,
            pullOffDistance
        );
    }
}
