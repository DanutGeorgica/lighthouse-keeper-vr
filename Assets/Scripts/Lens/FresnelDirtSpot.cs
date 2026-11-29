using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

[DisallowMultipleComponent]
[RequireComponent(typeof(DecalProjector))]
[RequireComponent(typeof(BoxCollider))]
public class FresnelDirtSpot : MonoBehaviour
{
    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    [SerializeField] private DecalProjector decalProjector;
    [SerializeField] private BoxCollider cleaningCollider;

    // =========================================================
    // CLEANING SETTINGS
    // =========================================================

    [Header("Cleaning Settings")]
    [Tooltip("Initial dirt opacity. 1 = fully visible, 0 = completely clean.")]
    [SerializeField, Range(0f, 1f)]
    private float startingDirtAmount = 1f;

    // =========================================================
    // DEBUG
    // =========================================================

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]
    [SerializeField, Range(0f, 1f)] private float currentDirtAmount;
    [SerializeField] private bool isCleaned;

    public float DirtAmount => currentDirtAmount;
    public bool IsCleaned => isCleaned;

    /// <summary>Raised once when this dirt spot has been completely cleaned.</summary>
    public event Action<FresnelDirtSpot> Cleaned;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        CacheReferences();
        ResetDirtState();
    }

    private void CacheReferences()
    {
        if (decalProjector == null)
            decalProjector = GetComponent<DecalProjector>();

        if (cleaningCollider == null)
            cleaningCollider = GetComponent<BoxCollider>();
    }

    // =========================================================
    // SPAWNER CONTROL
    // =========================================================

    /// <summary>Activates this pre-positioned dirt slot and resets it to full dirt.</summary>
    public void ActivateSpot()
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        // Awake runs when an initially inactive slot is first activated.
        CacheReferences();
        ResetDirtState();

        if (enableDebugLogs)
            Debug.Log($"[{gameObject.name}] Dirt spot activated.", this);
    }

    private void ResetDirtState()
    {
        currentDirtAmount = Mathf.Clamp01(startingDirtAmount);
        isCleaned = false;

        if (decalProjector != null)
        {
            decalProjector.enabled = true;
            decalProjector.fadeFactor = currentDirtAmount;
        }

        if (cleaningCollider != null)
        {
            cleaningCollider.isTrigger = true;
            cleaningCollider.enabled = true;
        }
    }

    // =========================================================
    // CLEANING
    // =========================================================

    /// <summary>
    /// Reduces this spot's dirt amount. The amount is normalized from 0 to 1.
    /// </summary>
    public void Clean(float amount)
    {
        if (isCleaned || !gameObject.activeInHierarchy || amount <= 0f)
            return;

        currentDirtAmount = Mathf.Max(0f, currentDirtAmount - amount);
        UpdateVisual();

        if (currentDirtAmount <= 0.001f)
            CompleteCleaning();
    }

    private void UpdateVisual()
    {
        if (decalProjector != null)
            decalProjector.fadeFactor = currentDirtAmount;
    }

    private void CompleteCleaning()
    {
        if (isCleaned)
            return;

        isCleaned = true;
        currentDirtAmount = 0f;
        UpdateVisual();

        if (cleaningCollider != null)
            cleaningCollider.enabled = false;

        if (enableDebugLogs)
            Debug.Log($"[{gameObject.name}] Dirt spot completely cleaned.", this);

        // Notify the spawner before disabling this object.
        Cleaned?.Invoke(this);

        // Keep the slot in the hierarchy so it can be reused later.
        gameObject.SetActive(false);
    }

    // =========================================================
    // INSPECTOR VALIDATION
    // =========================================================

    private void OnValidate()
    {
        startingDirtAmount = Mathf.Clamp01(startingDirtAmount);
        CacheReferences();

        if (cleaningCollider != null)
            cleaningCollider.isTrigger = true;

        if (decalProjector != null && !Application.isPlaying)
            decalProjector.fadeFactor = startingDirtAmount;
    }
}
