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

    [Tooltip("Assign the transform whose rotation follows the Fresnel glass panels.")]
    [SerializeField] private Transform opticToMonitor;

    // =========================================================
    // CLEANING SETTINGS
    // =========================================================

    [Header("Cleaning Settings")]
    [Tooltip("Minimum movement speed of the wiping contact, in metres per second.")]
    [SerializeField, Min(0f)] private float minimumWipeSpeed = 0.03f;

    [Tooltip("Normalized dirt amount removed per second while wiping. 1 = fully dirty.")]
    [SerializeField, Min(0f)] private float cleaningAmountPerSecond = 0.35f;

    [Header("Optic Movement")]
    [SerializeField] private bool requireOpticStopped = true;

    [Tooltip("Maximum allowed optic rotation speed, in degrees per second.")]
    [SerializeField, Min(0f)] private float maximumOpticAngularSpeed = 1f;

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
    [SerializeField] private float currentOpticAngularSpeed;
    [SerializeField] private string currentDirtSpotName;

    private Vector3 previousWipePosition;
    private Quaternion previousOpticRotation;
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

        if (requireOpticStopped && opticToMonitor == null)
        {
            Debug.LogError(
                "[CleaningCloth] Optic To Monitor is missing. Assign the " +
                "transform that physically rotates the Fresnel panels.",
                this
            );

            enabled = false;
        }
    }

    private void Start()
    {
        previousWipePosition = transform.position;

        if (opticToMonitor != null)
            previousOpticRotation = opticToMonitor.rotation;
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

        if (opticToMonitor != null)
        {
            currentOpticAngularSpeed = Quaternion.Angle(
                previousOpticRotation,
                opticToMonitor.rotation
            ) / fixedDeltaTime;

            previousOpticRotation = opticToMonitor.rotation;
        }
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
        if (requireOpticStopped &&
            currentOpticAngularSpeed > maximumOpticAngularSpeed)
        {
            return;
        }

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
