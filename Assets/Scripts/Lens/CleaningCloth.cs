using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class CleaningCloth : MonoBehaviour
{
    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    [SerializeField] private XRGrabInteractable grabInteractable;

    [Tooltip("The beacon that turns the lens. Asked whether the lens is standing still.")]
    [SerializeField] private LighthouseBeacon beacon;

    // =========================================================
    // CLEANING SETTINGS
    // =========================================================

    [Header("Cleaning Settings")]
    [Tooltip("Minimum movement speed of the wiping contact, in metres per second.")]
    [SerializeField, Min(0f)] private float minimumWipeSpeed = 0.03f;

    [Tooltip("Normalized dirt amount removed per second while wiping. 1 = fully dirty.")]
    [SerializeField, Min(0f)] private float cleaningAmountPerSecond = 0.35f;

    [Header("Optic Movement")]
    [Tooltip("The cloth only cleans while the lens stands still (braked, or the beacon is off).")]
    [SerializeField] private bool requireOpticStopped = true;

    // =========================================================
    // DEBUG
    // =========================================================

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private bool isClothHeld;
    [SerializeField] private float currentWipeSpeed;
    [SerializeField] private string currentDirtSpotName;

    private Vector3 previousWipePosition;
    private FresnelDirtSpot currentDirtSpot;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        BoxCollider wipeCollider = GetComponent<BoxCollider>();
        wipeCollider.isTrigger = true;

        if (grabInteractable == null)
            grabInteractable = GetComponentInParent<XRGrabInteractable>();

        if (grabInteractable == null)
        {
            Debug.LogError(
                "[CleaningCloth] No XRGrabInteractable was found on this object " +
                "or its parents. Assign the cloth's root XRGrabInteractable.",
                this
            );

            enabled = false;
            return;
        }

        if (requireOpticStopped && beacon == null)
        {
            Debug.LogError(
                "[CleaningCloth] Beacon is missing. Assign the " +
                "LighthouseBeacon that turns the lens.",
                this
            );

            enabled = false;
        }
    }

    private void Start()
    {
        previousWipePosition = transform.position;
    }

    // =========================================================
    // MOVEMENT TRACKING
    // =========================================================

    private void FixedUpdate()
    {
        isClothHeld = grabInteractable != null && grabInteractable.isSelected;

        float fixedDeltaTime = Time.fixedDeltaTime;
        if (fixedDeltaTime <= 0f)
            return;

        currentWipeSpeed = Vector3.Distance(
            transform.position,
            previousWipePosition
        ) / fixedDeltaTime;

        previousWipePosition = transform.position;
    }

    // =========================================================
    // CLEANING DETECTION
    // =========================================================

    private void OnTriggerStay(Collider other)
    {
        if (!isClothHeld)
            return;

        if (currentWipeSpeed < minimumWipeSpeed)
            return;

        // Cleaning is allowed only while the optic is physically stationary.
        if (requireOpticStopped && beacon.IsTurning)
            return;

        FresnelDirtSpot dirtSpot = other.GetComponentInParent<FresnelDirtSpot>();
        if (dirtSpot == null || dirtSpot.IsCleaned)
            return;

        if (currentDirtSpot != dirtSpot)
        {
            currentDirtSpot = dirtSpot;
            currentDirtSpotName = dirtSpot.name;

            if (enableDebugLogs)
            {
                Debug.Log(
                    $"[CleaningCloth] Started wiping {dirtSpot.name}.",
                    this
                );
            }
        }

        dirtSpot.Clean(cleaningAmountPerSecond * Time.fixedDeltaTime);
    }

    private void OnTriggerExit(Collider other)
    {
        FresnelDirtSpot dirtSpot = other.GetComponentInParent<FresnelDirtSpot>();

        if (dirtSpot != null && dirtSpot == currentDirtSpot)
            StopWiping();
    }


    private void StopWiping()
    {
        if (currentDirtSpot == null)
            return;

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[CleaningCloth] Stopped wiping {currentDirtSpot.name}.",
                this
            );
        }

        currentDirtSpot = null;
        currentDirtSpotName = string.Empty;
    }
}
