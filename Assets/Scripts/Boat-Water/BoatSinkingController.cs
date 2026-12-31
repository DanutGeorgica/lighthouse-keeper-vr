using System;
using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(BoxCollider))]
public class BoatSinkingController : MonoBehaviour
{
    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]

    [Tooltip("The parent GameObject containing all obstacle objects.")]
    [SerializeField] private Transform debrisRoot;

    [SerializeField] private Rigidbody boatRigidbody;

    [SerializeField] private BoxCollider obstacleSensor;

    [Tooltip("Assign the waypoint movement and water-following scripts.")]
    [SerializeField] private Behaviour[] movementComponentsToDisable;

    [Tooltip("Fire or smoke particle systems that activate on impact.")]
    [SerializeField] private ParticleSystem[] fireEffects;

    // =========================================================
    // SINKING SETTINGS
    // =========================================================

    [Header("Sinking Settings")]

    [Tooltip("How far the boat sinks below its original position.")]
    [SerializeField, Min(0f)]
    private float sinkDepth = 3f;

    [Tooltip("How long the sinking animation takes.")]
    [SerializeField, Min(0.1f)]
    private float sinkDuration = 8f;

    [Tooltip("Additional local rotation applied while sinking.")]
    [SerializeField]
    private Vector3 sinkTiltEuler = new Vector3(18f, 0f, 12f);

    [Tooltip("Deactivate the boat when the sinking animation finishes.")]
    [SerializeField]
    private bool deactivateAfterSinking = true;

    [Tooltip("Additional delay before deactivating the boat.")]
    [SerializeField, Min(0f)]
    private float deactivationDelay = 1f;

    // =========================================================
    // DEBUG
    // =========================================================

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]

    [SerializeField] private bool isSinking;

    [SerializeField] private bool hasSunk;

    [SerializeField] private string lastObstacleHit;

    public bool IsSinking => isSinking;

    public bool HasSunk => hasSunk;

    private Coroutine sinkingCoroutine;

    public event Action SinkingCompleted;

    public void ConfigureDebrisRoot(Transform root)
    {
        debrisRoot = root;
    }

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        if (boatRigidbody == null)
            boatRigidbody = GetComponent<Rigidbody>();

        if (obstacleSensor == null)
            obstacleSensor = GetComponent<BoxCollider>();

        if (debrisRoot == null)
        {
            Debug.LogError(
                "[BoatSinkingController] Debris Root reference is missing!",
                this
            );

            enabled = false;
            return;
        }

        if (boatRigidbody == null || obstacleSensor == null)
        {
            Debug.LogError(
                "[BoatSinkingController] Required Rigidbody or Box Collider is missing!",
                this
            );

            enabled = false;
            return;
        }

        if (!obstacleSensor.isTrigger)
        {
            Debug.LogError(
                "[BoatSinkingController] Obstacle Sensor must have Is Trigger enabled!",
                this
            );

            enabled = false;
            return;
        }

        if (!boatRigidbody.isKinematic)
        {
            Debug.LogWarning(
                "[BoatSinkingController] Boat Rigidbody should be Kinematic!",
                this
            );
        }

        // Make sure fire effects don't play before the boat is hit.
        foreach (ParticleSystem effect in fireEffects)
        {
            if (effect == null)
                continue;

            effect.Stop(
                true,
                ParticleSystemStopBehavior.StopEmittingAndClear
            );

            // Avoid deactivating the boat root accidentally.
            if (effect.gameObject != gameObject)
                effect.gameObject.SetActive(false);
        }
    }

    // =========================================================
    // OBSTACLE DETECTION
    // =========================================================

    private void OnTriggerEnter(Collider other)
    {
        if (isSinking || hasSunk)
            return;

        if (!BelongsToDebris(other.transform))
            return;

        BeginSinking(other);
    }

    private bool BelongsToDebris(Transform other)
    {
        if (other == null || debrisRoot == null)
            return false;

        // Only accept the Debris parent itself or its descendants.
        return other == debrisRoot || other.IsChildOf(debrisRoot);
    }

    // =========================================================
    // BEGIN SINKING
    // =========================================================

    private void BeginSinking(Collider obstacle)
    {
        BeginSinking(obstacle != null ? obstacle.name : "unknown");
    }

    /// <summary>
    /// Sinks the boat without a collision, e.g. a boat lost in a fog bank
    /// that ran aground. Same sequence as hitting debris.
    /// </summary>
    public void SinkNow(string reason)
    {
        BeginSinking(string.IsNullOrEmpty(reason) ? "unknown" : reason);
    }

    private void BeginSinking(string cause)
    {
        if (isSinking || hasSunk)
            return;

        isSinking = true;

        lastObstacleHit = cause;

        if (enableDebugLogs)
        {
            Debug.LogWarning(
                $"[BoatSinkingController] Boat hit {cause}! " +
                "Beginning sinking sequence.",
                this
            );
        }

        // Prevent additional obstacle detections.
        obstacleSensor.enabled = false;

        // Stop the existing boat movement systems.
        DisableMovementComponents();

        // Activate fire effects.
        ActivateFireEffects();

        // Start the sinking animation.
        sinkingCoroutine = StartCoroutine(SinkRoutine());
    }

    // =========================================================
    // STOP BOAT MOVEMENT
    // =========================================================

    private void DisableMovementComponents()
    {
        if (movementComponentsToDisable == null)
            return;

        foreach (Behaviour component in movementComponentsToDisable)
        {
            if (component == null || component == this)
                continue;

            component.enabled = false;
        }
    }

    // =========================================================
    // FIRE EFFECTS
    // =========================================================

    private void ActivateFireEffects()
    {
        if (fireEffects == null)
            return;

        foreach (ParticleSystem effect in fireEffects)
        {
            if (effect == null)
                continue;

            effect.gameObject.SetActive(true);
            effect.Play(true);
        }
    }

    // =========================================================
    // SINKING ANIMATION
    // =========================================================

    private IEnumerator SinkRoutine()
    {
        Vector3 startingPosition = boatRigidbody.position;

        Quaternion startingRotation = boatRigidbody.rotation;

        Vector3 targetPosition =
            startingPosition + Vector3.down * sinkDepth;

        Quaternion targetRotation =
            startingRotation * Quaternion.Euler(sinkTiltEuler);

        float elapsedTime = 0f;

        while (elapsedTime < sinkDuration)
        {
            elapsedTime += Time.fixedDeltaTime;

            float progress = Mathf.Clamp01(
                elapsedTime / sinkDuration
            );

            // Smoothly accelerate and decelerate the sinking.
            float easedProgress = Mathf.SmoothStep(
                0f,
                1f,
                progress
            );

            Vector3 currentPosition = Vector3.Lerp(
                startingPosition,
                targetPosition,
                easedProgress
            );

            Quaternion currentRotation = Quaternion.Slerp(
                startingRotation,
                targetRotation,
                easedProgress
            );

            boatRigidbody.MovePosition(currentPosition);
            boatRigidbody.MoveRotation(currentRotation);

            yield return new WaitForFixedUpdate();
        }

        // Ensure the boat reaches its exact final pose.
        boatRigidbody.position = targetPosition;
        boatRigidbody.rotation = targetRotation;

        isSinking = false;
        hasSunk = true;

        if (enableDebugLogs)
        {
            Debug.Log(
                "[BoatSinkingController] Boat has finished sinking.",
                this
            );
        }

        // Deactivate the boat once the animation is complete.
        if (deactivateAfterSinking)
        {
            if (deactivationDelay > 0f)
                yield return new WaitForSeconds(deactivationDelay);

            SinkingCompleted?.Invoke();
            gameObject.SetActive(false);
        }

        sinkingCoroutine = null;
    }

    // =========================================================
    // INSPECTOR VALIDATION
    // =========================================================

    private void OnValidate()
    {
        sinkDepth = Mathf.Max(0f, sinkDepth);

        sinkDuration = Mathf.Max(0.1f, sinkDuration);

        deactivationDelay = Mathf.Max(0f, deactivationDelay);
    }
}
