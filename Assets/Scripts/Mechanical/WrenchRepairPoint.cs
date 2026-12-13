
using System;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public class WrenchRepairPoint : MonoBehaviour
{
    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    [SerializeField] private Transform wrenchSocket;
    [SerializeField] private Transform boltVisual;
    [SerializeField] private SphereCollider engagementCollider;

    // =========================================================
    // LATCHING SETTINGS
    // =========================================================

    [Header("Latching Settings")]
    [SerializeField, Min(0.001f)]
    private float maximumEngagementDistance = 0.06f;

    [SerializeField, Range(0f, 180f)]
    private float maximumAlignmentAngle = 180f;

    [SerializeField]
    private bool allowWrench = true;

    // =========================================================
    // THREADED MOVEMENT
    // =========================================================

    public enum TighteningDirection
    {
        Clockwise,
        CounterClockwise
    }

    [Header("Threaded Movement")]

    [Tooltip("Axial distance travelled per complete 360-degree revolution.")]
    [SerializeField, Min(0.0001f)]
    private float threadPitch = 0.004f;

    [Tooltip("Maximum distance the bolt travels between its loosened and installed positions.")]
    [SerializeField, Min(0.0001f)]
    private float maximumThreadTravel = 0.024f;

    [Tooltip("Which rotational direction tightens the bolt, viewed from the bolt head.")]
    [SerializeField]
    private TighteningDirection tighteningDirection =
        TighteningDirection.CounterClockwise;

    // =========================================================
    // DEBUG
    // =========================================================

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]

    [SerializeField] private bool isOccupied;

    [SerializeField] private float currentWrenchAngle;

    [SerializeField] private float currentThreadTravel;

    [SerializeField] private bool isManagedByMechanicalFault;

    [SerializeField] private bool isMechanicalFaultActive;

    [SerializeField] private bool isFullyTightened;

    private WrenchController occupyingWrench;

    // =========================================================
    // ORIGINAL INSTALLED POSE
    // =========================================================

    // All positions are stored relative to this repair point's Transform.
    // This lets the entire assembly move without losing its reference pose.

    private Vector3 installedBoltPositionLocal;

    private Vector3 installedSocketPositionLocal;

    private Quaternion installedBoltRotationLocal;

    private Vector3 installedSocketForwardLocal;

    private Vector3 installedColliderCenter;

    private bool hasCapturedInstalledPose;

    // Interaction availability.
    // Defaults to true to preserve standalone WrenchRepairPoint behaviour.

    private bool isRepairAvailable = true;

    // =========================================================
    // PUBLIC PROPERTIES
    // =========================================================

    public Transform WrenchSocket => wrenchSocket;

    public Transform BoltVisual => boltVisual;

    public float MaximumEngagementDistance =>
        maximumEngagementDistance;

    public float MaximumAlignmentAngle =>
        maximumAlignmentAngle;

    public bool IsOccupied => isOccupied;

    public bool CanAcceptWrench =>
        allowWrench &&
        isRepairAvailable &&
        occupyingWrench == null;

    public bool IsMechanicalFaultActive =>
        isMechanicalFaultActive;

    public bool IsFullyTightened =>
        isFullyTightened;

    public bool CanActivateMechanicalFault =>
        isManagedByMechanicalFault &&
        allowWrench &&
        !isMechanicalFaultActive &&
        occupyingWrench == null &&
        hasCapturedInstalledPose;

    public float CurrentWrenchAngle => currentWrenchAngle;

    public float CurrentThreadTravel => currentThreadTravel;

    public float MaximumThreadTravel => maximumThreadTravel;

    public float ThreadTravelPercentage =>
        maximumThreadTravel > 0f
            ? Mathf.Clamp01(currentThreadTravel / maximumThreadTravel)
            : 1f;

    // =========================================================
    // EVENTS
    // =========================================================

    public event Action<float> WrenchRotationChanged;

    public event Action<float> ThreadTravelChanged;

    /// <summary>
    /// Invoked once when this bolt reaches its fully tightened position.
    /// </summary>
    public event Action<WrenchRepairPoint> FullyTightened;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        Collider targetCollider = GetComponent<Collider>();

        if (!targetCollider.isTrigger)
        {
            Debug.LogWarning(
                "[WrenchRepairPoint] Target Collider should have Is Trigger enabled!",
                this
            );
        }

        if (engagementCollider == null)
            engagementCollider = GetComponent<SphereCollider>();

        CaptureInstalledPose();
    }

    // =========================================================
    // ORIGINAL POSE CAPTURE
    // =========================================================

    private bool CaptureInstalledPose()
    {
        if (hasCapturedInstalledPose)
            return true;

        if (wrenchSocket == null || boltVisual == null)
        {
            Debug.LogError(
                "[WrenchRepairPoint] Wrench Socket or Bolt Visual is missing!",
                this
            );

            return false;
        }

        installedBoltPositionLocal =
            transform.InverseTransformPoint(boltVisual.position);

        installedSocketPositionLocal =
            transform.InverseTransformPoint(wrenchSocket.position);

        installedBoltRotationLocal =
            Quaternion.Inverse(transform.rotation) *
            boltVisual.rotation;

        installedSocketForwardLocal =
            transform.InverseTransformDirection(wrenchSocket.forward).normalized;

        if (engagementCollider != null)
        {
            installedColliderCenter =
                engagementCollider.center;
        }

        hasCapturedInstalledPose = true;

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[{gameObject.name}] Original installed bolt pose captured.",
                this
            );
        }

        return true;
    }

    private void RestoreInstalledRotation()
    {
        if (boltVisual == null)
            return;

        boltVisual.rotation =
            transform.rotation * installedBoltRotationLocal;
    }

    // =========================================================
    // MECHANICAL FAULT PREPARATION
    // =========================================================

    /// <summary>
    /// Registers this repair point as part of a mechanical fault.
    /// The bolt remains installed and cannot be interacted with
    /// until ActivateMechanicalFault() is called.
    /// </summary>
    public bool PrepareForMechanicalFault()
    {
        if (!CaptureInstalledPose())
            return false;

        if (!allowWrench)
        {
            Debug.LogError(
                $"[{gameObject.name}] Wrench interaction is disabled. " +
                "This bolt cannot be used in a mechanical fault.",
                this
            );

            return false;
        }

        if (occupyingWrench != null)
        {
            Debug.LogWarning(
                $"[{gameObject.name}] Cannot prepare a bolt " +
                "while it is occupied by a wrench.",
                this
            );

            return false;
        }

        isManagedByMechanicalFault = true;

        isMechanicalFaultActive = false;

        isRepairAvailable = false;

        isFullyTightened = false;

        currentWrenchAngle = 0f;

        // A normally installed bolt is at maximum thread travel.
        currentThreadTravel = maximumThreadTravel;

        RestoreInstalledRotation();

        ApplyThreadTravelPosition();

        ThreadTravelChanged?.Invoke(currentThreadTravel);

        return true;
    }

    // =========================================================
    // MECHANICAL FAULT ACTIVATION
    // =========================================================

    /// <summary>
    /// Moves this bolt outward from its original installed position
    /// and enables wrench interaction.
    /// </summary>
    public bool ActivateMechanicalFault()
    {
        if (!isManagedByMechanicalFault ||
            !CaptureInstalledPose())
        {
            return false;
        }

        if (!CanActivateMechanicalFault)
        {
            Debug.LogWarning(
                $"[{gameObject.name}] Cannot activate mechanical fault " +
                "for this bolt. It may already be active, occupied, " +
                "or configured incorrectly.",
                this
            );

            return false;
        }

        isMechanicalFaultActive = true;

        isRepairAvailable = true;

        isFullyTightened = false;

        currentWrenchAngle = 0f;

        // Zero travel means the bolt is fully loosened.
        currentThreadTravel = 0f;

        RestoreInstalledRotation();

        // Move the bolt outward by its maximum thread travel.
        ApplyThreadTravelPosition();

        ThreadTravelChanged?.Invoke(currentThreadTravel);

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[{gameObject.name}] Mechanical fault activated. " +
                $"Bolt moved outward by {maximumThreadTravel * 1000f:F1} mm.",
                this
            );
        }

        return true;
    }

    // =========================================================
    // WRENCH OCCUPANCY
    // =========================================================

    public bool TryOccupy(WrenchController wrench)
    {
        if (!CanAcceptWrench || wrench == null)
            return false;

        if (occupyingWrench != null &&
            occupyingWrench != wrench)
        {
            return false;
        }

        occupyingWrench = wrench;

        isOccupied = true;

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[{gameObject.name}] Wrench attached.",
                this
            );
        }

        return true;
    }

    public void Release(WrenchController wrench)
    {
        if (occupyingWrench != wrench)
            return;

        occupyingWrench = null;

        isOccupied = false;

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[{gameObject.name}] Wrench detached.",
                this
            );
        }
    }

    // =========================================================
    // BOLT ROTATION AND THREADED MOVEMENT
    // =========================================================

    public void ApplyWrenchRotation(float angleDelta, Vector3 worldAxis)
    {
        if (Mathf.Approximately(angleDelta, 0f))
            return;

        if (boltVisual == null || wrenchSocket == null)
            return;

        // When managed by a mechanical fault, only allow rotation
        // while the fault is active and this bolt is not repaired.
        if (isManagedByMechanicalFault &&
            (!isMechanicalFaultActive || isFullyTightened))
        {
            return;
        }

        Vector3 normalizedAxis = worldAxis.normalized;

        if (normalizedAxis.sqrMagnitude < 0.001f)
            return;

        // -----------------------------------------------------
        // ROTATE THE BOLT
        // -----------------------------------------------------

        currentWrenchAngle += angleDelta;

        boltVisual.rotation =
            Quaternion.AngleAxis(angleDelta, normalizedAxis) *
            boltVisual.rotation;

        // -----------------------------------------------------
        // CALCULATE THREADED MOVEMENT
        // -----------------------------------------------------

        float tighteningSign =
            tighteningDirection == TighteningDirection.Clockwise
                ? -1f
                : 1f;

        float requestedTravel =
            (angleDelta * tighteningSign / 360f) *
            threadPitch;

        currentThreadTravel = Mathf.Clamp(
            currentThreadTravel + requestedTravel,
            0f,
            maximumThreadTravel
        );

        // Recalculate the position from the original installed pose.
        // This avoids accumulated positional drift.
        ApplyThreadTravelPosition();

        // -----------------------------------------------------
        // NOTIFY LISTENERS
        // -----------------------------------------------------

        WrenchRotationChanged?.Invoke(angleDelta);

        ThreadTravelChanged?.Invoke(currentThreadTravel);

        // -----------------------------------------------------
        // COMPLETION CHECK
        // -----------------------------------------------------

        if (isManagedByMechanicalFault &&
            isMechanicalFaultActive &&
            !isFullyTightened &&
            currentThreadTravel >= maximumThreadTravel - 0.00001f)
        {
            CompleteBoltRepair();
        }

        // -----------------------------------------------------
        // DEBUG
        // -----------------------------------------------------

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[{gameObject.name}] " +
                $"Rotation: {currentWrenchAngle:F1} degrees. " +
                $"Thread travel: {currentThreadTravel * 1000f:F2} mm / " +
                $"{maximumThreadTravel * 1000f:F2} mm.",
                this
            );
        }
    }

    // =========================================================
    // APPLY THREAD POSITION
    // =========================================================

    private void ApplyThreadTravelPosition()
    {
        if (!hasCapturedInstalledPose ||
            boltVisual == null ||
            wrenchSocket == null)
        {
            return;
        }

        float axialOffset;

        if (isManagedByMechanicalFault)
        {
            // The installed position represents maximum travel.
            // A fault starts at zero travel, protruding outward.
            axialOffset =
                maximumThreadTravel - currentThreadTravel;
        }
        else
        {
            // Preserve the original standalone behaviour:
            // tightening moves inward from the initial position.
            axialOffset = -currentThreadTravel;
        }

        Vector3 worldAxis =
            transform.TransformDirection(installedSocketForwardLocal).normalized;

        Vector3 worldDisplacement =
            worldAxis * axialOffset;

        boltVisual.position =
            transform.TransformPoint(installedBoltPositionLocal) +
            worldDisplacement;

        wrenchSocket.position =
            transform.TransformPoint(installedSocketPositionLocal) +
            worldDisplacement;

        if (engagementCollider != null)
        {
            Vector3 colliderDisplacement =
                engagementCollider.transform.InverseTransformVector(
                    worldDisplacement
                );

            engagementCollider.center =
                installedColliderCenter + colliderDisplacement;
        }
    }

    // =========================================================
    // BOLT REPAIR COMPLETION
    // =========================================================

    private void CompleteBoltRepair()
    {
        if (isFullyTightened)
            return;

        // Clamp to the exact installed position.
        currentThreadTravel = maximumThreadTravel;

        isFullyTightened = true;

        isMechanicalFaultActive = false;

        // Prevent another wrench from engaging this bolt.
        isRepairAvailable = false;

        ApplyThreadTravelPosition();

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[{gameObject.name}] Bolt fully tightened and repaired.",
                this
            );
        }

        FullyTightened?.Invoke(this);
    }

    // =========================================================
    // INSPECTOR VALIDATION
    // =========================================================

    private void OnValidate()
    {
        maximumEngagementDistance = Mathf.Max(
            0.001f,
            maximumEngagementDistance
        );

        maximumAlignmentAngle = Mathf.Clamp(
            maximumAlignmentAngle,
            0f,
            180f
        );

        threadPitch = Mathf.Max(
            0.0001f,
            threadPitch
        );

        maximumThreadTravel = Mathf.Max(
            0.0001f,
            maximumThreadTravel
        );
    }
}
