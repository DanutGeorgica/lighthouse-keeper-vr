using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class FresnelDirtSpawner : MonoBehaviour
{
    // =========================================================
    // DEBUG
    // =========================================================

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private int totalDirtSlots;
    [SerializeField] private int activeDirtSpotCount;

    private FresnelDirtSpot[] dirtSpots = Array.Empty<FresnelDirtSpot>();
    private readonly HashSet<FresnelDirtSpot> activeSpots =
        new HashSet<FresnelDirtSpot>();

    public int TotalDirtSlots => totalDirtSlots;
    public int ActiveDirtSpotCount => activeDirtSpotCount;
    public bool HasActiveDirtSpots => activeDirtSpotCount > 0;

    /// <summary>Raised whenever one preconfigured dirt spot has been cleaned.</summary>
    public event Action<FresnelDirtSpot> DirtSpotCleaned;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        // Include inactive children because all dirt slots start disabled.
        dirtSpots = GetComponentsInChildren<FresnelDirtSpot>(true);
        totalDirtSlots = dirtSpots.Length;

        foreach (FresnelDirtSpot spot in dirtSpots)
        {
            if (spot == null)
                continue;

            spot.Cleaned += HandleDirtSpotCleaned;

            if (spot.gameObject.activeSelf)
                activeSpots.Add(spot);
        }

        UpdateRuntimeInformation();

        if (totalDirtSlots == 0)
        {
            Debug.LogError(
                "[FresnelDirtSpawner] No FresnelDirtSpot components were found " +
                "in this object or its children. Add the component to each of " +
                "the 16 pre-positioned dirt slots.",
                this
            );
        }
        else if (enableDebugLogs)
        {
            Debug.Log(
                $"[FresnelDirtSpawner] Found {totalDirtSlots} preconfigured dirt slots.",
                this
            );
        }
    }

    // =========================================================
    // SPAWNING API
    // =========================================================

    /// <summary>
    /// Activates one randomly selected inactive dirt slot.
    /// Returns true if a slot was successfully activated.
    /// This component does not schedule or automatically spawn dirt.
    /// </summary>
    public bool SpawnRandomDirtSpot()
    {
        List<FresnelDirtSpot> availableSpots = new List<FresnelDirtSpot>();

        foreach (FresnelDirtSpot spot in dirtSpots)
        {
            if (spot != null &&
                !spot.gameObject.activeSelf &&
                !activeSpots.Contains(spot))
            {
                availableSpots.Add(spot);
            }
        }

        if (availableSpots.Count == 0)
        {
            if (enableDebugLogs)
            {
                Debug.LogWarning(
                    "[FresnelDirtSpawner] No inactive dirt slots are available.",
                    this
                );
            }

            return false;
        }

        FresnelDirtSpot selectedSpot = availableSpots[
            UnityEngine.Random.Range(0, availableSpots.Count)
        ];

        activeSpots.Add(selectedSpot);
        selectedSpot.ActivateSpot();

        UpdateRuntimeInformation();

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[FresnelDirtSpawner] Activated dirt spot: {selectedSpot.name}.",
                this
            );
        }

        return true;
    }

    // =========================================================
    // CLEANING NOTIFICATION
    // =========================================================

    private void HandleDirtSpotCleaned(FresnelDirtSpot spot)
    {
        if (spot != null)
            activeSpots.Remove(spot);

        UpdateRuntimeInformation();

        DirtSpotCleaned?.Invoke(spot);
    }

    private void UpdateRuntimeInformation()
    {
        activeDirtSpotCount = activeSpots.Count;
    }

    // =========================================================
    // CLEANUP
    // =========================================================

    private void OnDestroy()
    {
        foreach (FresnelDirtSpot spot in dirtSpots)
        {
            if (spot != null)
                spot.Cleaned -= HandleDirtSpotCleaned;
        }
    }
}
