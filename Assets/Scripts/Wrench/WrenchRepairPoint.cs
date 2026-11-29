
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
    private float threadPitch = 0.002f;

    [Tooltip("Maximum distance the bolt can travel into the mounting plate.")]
    [SerializeField, Min(0f)]
    private float maximumThreadTravel = 0.012f;

    [Tooltip("Which rotational direction tightens the bolt, viewed from the bolt head.")]
    [SerializeField]
    private TighteningDirection tighteningDirection =
        TighteningDirection.Clockwise;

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

    private WrenchController occupyingWrench;

    // =========================================================
    // PUBLIC PROPERTIES
    // =========================================================

    public Transform WrenchSocket => wrenchSocket;

    public float MaximumEngagementDistance =>
        maximumEngagementDistance;

    public float MaximumAlignmentAngle =>
        maximumAlignmentAngle;

    public bool IsOccupied => isOccupied;

    public bool CanAcceptWrench =>
        allowWrench && occupyingWrench == null;

    public float CurrentWrenchAngle => currentWrenchAngle;

    public float CurrentThreadTravel => currentThreadTravel;

    public float ThreadTravelPercentage =>
        maximumThreadTravel > 0f
            ? currentThreadTravel / maximumThreadTravel
            : 1f;

    // =========================================================
    // EVENTS
    // =========================================================

    public event Action<float> WrenchRotationChanged;

    public event Action<float> ThreadTravelChanged;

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

        if (wrenchSocket == null)
        {
            Debug.LogError(
                "[WrenchRepairPoint] Wrench Socket reference is missing!",
                this
            );
        }

        if (boltVisual == null)
        {
            Debug.LogError(
                "[WrenchRepairPoint] Bolt Visual reference is missing!",
                this
            );
        }

        if (engagementCollider == null)
            engagementCollider = GetComponent<SphereCollider>();
    }

    // =========================================================
    // WRENCH OCCUPANCY
    // =========================================================

    public bool TryOccupy(WrenchController wrench)
    {
        if (!allowWrench || wrench == null)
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

        Vector3 normalizedAxis = worldAxis.normalized;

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

        // Clockwise is negative rotation around the positive
        // bolt axis when viewed from the bolt head.
        float tighteningSign =
            tighteningDirection == TighteningDirection.Clockwise
                ? -1f
                : 1f;

        // Calculate the requested axial travel.
        float requestedTravel =
            (angleDelta * tighteningSign / 360f) *
            threadPitch;

        // Keep travel within the allowed threaded range.
        float previousTravel = currentThreadTravel;

        currentThreadTravel = Mathf.Clamp(
            currentThreadTravel + requestedTravel,
            0f,
            maximumThreadTravel
        );

        float appliedTravel =
            currentThreadTravel - previousTravel;

        // -----------------------------------------------------
        // MOVE THE BOLT AND ITS SOCKET
        // -----------------------------------------------------

        if (!Mathf.Approximately(appliedTravel, 0f))
        {
            // Positive travel moves the bolt INTO the mounting plate.
            // The bolt shaft extends along the negative socket axis.
            Vector3 movement =
                -normalizedAxis * appliedTravel;

            // Move the bolt visual.
            boltVisual.position += movement;

            // Move the socket as well, so the latched wrench
            // follows the bolt as it travels.
            wrenchSocket.position += movement;

            // Keep the repair-point trigger centered on the bolt.
            if (engagementCollider != null)
            {
                engagementCollider.center +=
                    transform.InverseTransformVector(movement);
            }
        }

        // -----------------------------------------------------
        // NOTIFY LISTENERS
        // -----------------------------------------------------

        WrenchRotationChanged?.Invoke(angleDelta);

        ThreadTravelChanged?.Invoke(currentThreadTravel);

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
            0f,
            maximumThreadTravel
        );
    }
}
