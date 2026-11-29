
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public class WrenchHeadDetector : MonoBehaviour
{
    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    [SerializeField] private WrenchController wrenchController;

    // =========================================================
    // DEBUG
    // =========================================================

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        if (wrenchController == null)
            wrenchController = GetComponentInParent<WrenchController>();

        Collider headCollider = GetComponent<Collider>();

        if (!headCollider.isTrigger)
        {
            Debug.LogError(
                "[WrenchHeadDetector] WrenchHeadTrigger must have Is Trigger enabled!",
                this
            );
        }

        if (wrenchController == null)
        {
            Debug.LogError(
                "[WrenchHeadDetector] WrenchController reference is missing!",
                this
            );

            enabled = false;
        }
    }

    // =========================================================
    // PROXIMITY DETECTION
    // =========================================================

    private void OnTriggerStay(Collider other)
    {
        if (wrenchController == null ||
            !wrenchController.IsHeld ||
            wrenchController.IsLatched)
        {
            return;
        }

        WrenchRepairPoint repairPoint =
            other.GetComponentInParent<WrenchRepairPoint>();

        if (repairPoint == null)
            return;

        bool latched = wrenchController.TryLatch(repairPoint);

        if (latched && enableDebugLogs)
        {
            Debug.Log(
                $"[WrenchHeadDetector] Detected and engaged {repairPoint.name}.",
                this
            );
        }
    }
}
