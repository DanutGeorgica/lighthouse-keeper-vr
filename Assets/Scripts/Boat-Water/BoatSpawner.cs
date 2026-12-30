
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using HardArtcore.ShoreLine;

[DisallowMultipleComponent]
public class BoatSpawner : MonoBehaviour
{
    [Header("Prefab")]
    [SerializeField] private GameObject boatPrefab;

    [Header("Scene References")]
    [SerializeField] private WaterSurface waterSurface;
    [SerializeField] private Transform debrisRoot;

    [Header("Fallback Route")]
    [Tooltip("Used when a spawn point does not have its own initial route.")]
    [SerializeField] private BoatRoute initialRoute;

    public enum SpawnSelection
    {
        Sequential,
        RandomNoRepeat
    }

    [Header("Spawn Points")]
    [Tooltip("Each spawn point can define its own initial route.")]
    [SerializeField] private BoatSpawnPoint[] spawnPoints;

    [Tooltip(
        "Optional. Always used for the very first boat (the tutorial boat). " +
        "Later boats are chosen by Spawn Selection."
    )]
    [SerializeField] private BoatSpawnPoint firstSpawnPoint;

    [Tooltip(
        "Sequential cycles through the list in order. RandomNoRepeat picks " +
        "a random spawn point, never the same one twice in a row."
    )]
    [SerializeField]
    private SpawnSelection spawnSelection = SpawnSelection.RandomNoRepeat;

    [Header("Spawning")]
    [SerializeField] private bool spawnOnStart = true;
    [SerializeField, Min(1)] private int maxActiveBoats = 1;

    [Header("Runtime Control")]
    [Tooltip(
        "While true, boats that leave or sink are not replaced yet " +
        "(the tutorial uses this to keep one boat at a time). Pending " +
        "respawns happen as soon as it is switched off."
    )]
    [SerializeField] private bool respawnsPaused;

    public bool RespawnsPaused
    {
        get => respawnsPaused;
        set => respawnsPaused = value;
    }

    [Tooltip(
        "While true, no new boats spawn at all (the ShiftManager sets this " +
        "once a shift has had all its boats). Independent of Respawns Paused."
    )]
    [SerializeField] private bool spawningStopped;

    public bool SpawningStopped
    {
        get => spawningStopped;
        set => spawningStopped = value;
    }

    [Tooltip(
        "When no spawn point is currently allowed (e.g. every lane is " +
        "blocked by drifting hazards), try again after this many seconds."
    )]
    [SerializeField, Min(0.5f)] private float blockedSpawnRetryInterval = 2f;

    [Header("Despawn Point")]
    [SerializeField] private bool respawnAfterSuccessfulExit = true;

    [SerializeField, Min(0f)]
    private float successfulExitCleanupDelay = 2f;

    [Header("Sinking")]
    [SerializeField] private bool respawnAfterSinking = false;

    [Header("Respawning")]
    [SerializeField, Min(0f)] private float respawnDelay = 10f;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // BOAT TRACKING
    // =========================================================

    private sealed class BoatEntry
    {
        public GameObject Root;

        public BoatWaypointMovement Movement;
        public BoatWaypointActionHandler ActionHandler;
        public BoatSinkingController Sinking;

        public Action<Transform> DespawnRequestedHandler;
        public Action<Transform> WaitingForInstructionHandler;

        public Action SinkingCompletedHandler;

        public bool IsEnding;
    }

    private readonly List<BoatEntry> activeBoats =
        new List<BoatEntry>();

    private readonly HashSet<string> globalMovementBlockers =
        new HashSet<string>();

    private int nextSpawnPointIndex;
    private int spawnSequence;

    private bool firstSpawnUsed;
    private BoatSpawnPoint lastSpawnPoint;

    // True when the last selection found no allowed spawn point.
    private bool lastSpawnBlocked;

    /// <summary>
    /// Optional rule deciding whether a spawn point may be used right now
    /// (set by the PassageCoordinator). Null means every point is allowed.
    /// </summary>
    public Func<BoatSpawnPoint, bool> SpawnPointFilter { get; set; }

    public IReadOnlyList<BoatSpawnPoint> SpawnPoints =>
        spawnPoints ?? Array.Empty<BoatSpawnPoint>();

    private int pendingRespawnCount;
    private Coroutine respawnCoroutine;

    private bool isShuttingDown;

    // =========================================================
    // EVENTS
    // =========================================================

    public event Action<GameObject> BoatSpawned;

    public event Action<GameObject> BoatRemoved;

    public event Action<int> ActiveBoatCountChanged;

    public event Action<GameObject, Transform>
        BoatWaitingForInstruction;

    public event Action<GameObject, Transform>
        BoatDespawnRequested;

    public int ActiveBoatCount => activeBoats.Count;

    public GameObject GetActiveBoat(int index)
    {
        if (index < 0 || index >= activeBoats.Count)
            return null;

        return activeBoats[index].Root;
    }

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Start()
    {
        if (spawnOnStart)
            SpawnNow();
    }

    /// <summary>
    /// Spawns a boat right away; if no lane is allowed at the moment, the
    /// spawn is queued and retried. Used for a shift's first boat.
    /// </summary>
    public void SpawnNow()
    {
        if (SpawnBoat() == null && lastSpawnBlocked)
            QueueRespawn(true);
    }

    // =========================================================
    // SPAWNING
    // =========================================================

    /// <summary>
    /// Spawns a boat using the next spawn point's configured route.
    /// Falls back to the spawner's initialRoute if necessary.
    /// </summary>
    public GameObject SpawnBoat()
    {
        if (spawningStopped)
        {
            lastSpawnBlocked = false;
            return null;
        }

        BoatSpawnPoint spawnPoint = GetNextSpawnPoint();

        // Every lane is currently unfair: try again later instead of
        // falling back to the spawner's own position.
        if (spawnPoint == null && lastSpawnBlocked)
        {
            Log("No spawn point is allowed right now. Waiting.");
            return null;
        }

        BoatRoute route =
            spawnPoint != null && spawnPoint.InitialRoute != null
                ? spawnPoint.InitialRoute
                : initialRoute;

        Transform spawnTransform =
            spawnPoint != null
                ? spawnPoint.SpawnTransform
                : transform;

        return SpawnBoatAt(
            spawnTransform,
            route,
            spawnPoint != null && spawnPoint.InitialRoute == route
                ? spawnPoint.StartingWaypointOverride
                : -1
        );
    }

    /// <summary>
    /// Spawns a boat using the next spawn point but overrides
    /// its configured route.
    /// </summary>
    public GameObject SpawnBoat(BoatRoute route)
    {
        BoatSpawnPoint spawnPoint = GetNextSpawnPoint();

        Transform spawnTransform =
            spawnPoint != null
                ? spawnPoint.SpawnTransform
                : transform;

        return SpawnBoatAt(spawnTransform, route);
    }

    /// <summary>
    /// Spawns a boat at a specific spawn point using its route.
    /// </summary>
    public GameObject SpawnBoat(BoatSpawnPoint spawnPoint)
    {
        if (spawnPoint == null)
        {
            LogWarning("Cannot spawn at a null BoatSpawnPoint.");
            return null;
        }

        BoatRoute route =
            spawnPoint.InitialRoute != null
                ? spawnPoint.InitialRoute
                : initialRoute;

        return SpawnBoatAt(
            spawnPoint.SpawnTransform,
            route,
            spawnPoint.InitialRoute == route
                ? spawnPoint.StartingWaypointOverride
                : -1
        );
    }

    private GameObject SpawnBoatAt(
        Transform spawnTransform,
        BoatRoute route,
        int startingWaypointOverride = -1
    )
    {
        if (isShuttingDown)
            return null;

        if (boatPrefab == null)
        {
            Debug.LogError(
                "[BoatSpawner] No boat prefab assigned!",
                this
            );

            return null;
        }

        if (activeBoats.Count >= maxActiveBoats)
        {
            Log("Maximum active boat count reached.");
            return null;
        }

        if (boatPrefab.activeSelf)
        {
            Debug.LogError(
                "[BoatSpawner] The boat prefab root must be inactive. " +
                "Disable the root GameObject in the prefab.",
                this
            );

            return null;
        }

        if (waterSurface == null)
        {
            Debug.LogError(
                "[BoatSpawner] WaterSurface is not assigned!",
                this
            );

            return null;
        }

        if (spawnTransform == null)
            spawnTransform = transform;

        // The prefab remains inactive until all references
        // and event subscriptions have been configured.
        GameObject boat = Instantiate(
            boatPrefab,
            spawnTransform.position,
            spawnTransform.rotation
        );

        boat.name = $"{boatPrefab.name}_{++spawnSequence:00}";

        WaterPlaneBoatFollower waterFollower =
            boat.GetComponentInChildren<WaterPlaneBoatFollower>(true);

        BoatWaypointMovement movement =
            boat.GetComponentInChildren<BoatWaypointMovement>(true);

        BoatWaypointActionHandler actionHandler =
            boat.GetComponentInChildren<BoatWaypointActionHandler>(true);

        BoatSinkingController sinking =
            boat.GetComponentInChildren<BoatSinkingController>(true);

        if (waterFollower == null)
        {
            Debug.LogError(
                $"[BoatSpawner] '{boat.name}' has no " +
                "WaterPlaneBoatFollower!",
                boat
            );

            Destroy(boat);
            return null;
        }

        if (movement == null)
        {
            Debug.LogError(
                $"[BoatSpawner] '{boat.name}' has no " +
                "BoatWaypointMovement!",
                boat
            );

            Destroy(boat);
            return null;
        }

        if (actionHandler == null)
        {
            Debug.LogError(
                $"[BoatSpawner] '{boat.name}' has no " +
                "BoatWaypointActionHandler!",
                boat
            );

            Destroy(boat);
            return null;
        }

        if (sinking != null && debrisRoot == null)
        {
            Debug.LogError(
                "[BoatSpawner] The boat has a BoatSinkingController, " +
                "but no Debris root has been assigned!",
                this
            );

            Destroy(boat);
            return null;
        }

        // -----------------------------------------------------
        // INJECT SCENE REFERENCES
        // -----------------------------------------------------

        waterFollower.Configure(waterSurface);

        if (sinking != null)
            sinking.ConfigureDebrisRoot(debrisRoot);

        actionHandler.Configure(movement);

        // -----------------------------------------------------
        // CONFIGURE INITIAL ROUTE
        // -----------------------------------------------------

        if (route != null)
        {
            bool assigned = startingWaypointOverride >= 0
                ? movement.SetRoute(route.GetWaypoints(), startingWaypointOverride)
                : movement.SetRoute(route);

            if (!assigned)
            {
                Debug.LogError(
                    $"[BoatSpawner] Could not assign the initial " +
                    $"route to '{boat.name}'.",
                    boat
                );

                Destroy(boat);
                return null;
            }

            WarnIfFirstWaypointIsTooClose(
                boat,
                spawnTransform,
                route,
                movement
            );
        }
        else
        {
            movement.ClearRoute();

            LogWarning(
                $"'{boat.name}' spawned without an initial route."
            );
        }

        // -----------------------------------------------------
        // REGISTER EVENTS
        // -----------------------------------------------------

        BoatEntry entry = new BoatEntry
        {
            Root = boat,
            Movement = movement,
            ActionHandler = actionHandler,
            Sinking = sinking
        };

        entry.DespawnRequestedHandler =
            waypoint => HandleDespawnRequested(entry, waypoint);

        entry.WaitingForInstructionHandler =
            waypoint => HandleBoatWaiting(entry, waypoint);

        actionHandler.DespawnRequested +=
            entry.DespawnRequestedHandler;

        actionHandler.WaitingForInstruction +=
            entry.WaitingForInstructionHandler;

        if (sinking != null)
        {
            entry.SinkingCompletedHandler =
                () => HandleSinkingCompleted(entry);

            sinking.SinkingCompleted +=
                entry.SinkingCompletedHandler;
        }

        activeBoats.Add(entry);

        // Apply all currently active global movement restrictions.
        // This is important when a boat spawns during a lighthouse outage.
        foreach (string blockerId in globalMovementBlockers)
        {
            movement.SetMovementBlocker(
                blockerId,
                true
            );
        }

        // All dependencies and event subscriptions are ready.
        boat.SetActive(true);

        Log(
            $"Spawned '{boat.name}' at '{spawnTransform.name}'. " +
            $"Initial route: " +
            $"{(route != null ? route.name : "None")}."
        );

        BoatSpawned?.Invoke(boat);
        ActiveBoatCountChanged?.Invoke(activeBoats.Count);

        return boat;
    }

    private BoatSpawnPoint GetNextSpawnPoint()
    {
        BoatSpawnPoint selected = SelectSpawnPoint();

        if (selected != null)
            lastSpawnPoint = selected;

        return selected;
    }

    private bool IsSpawnAllowed(BoatSpawnPoint spawnPoint)
    {
        return spawnPoint != null &&
               (SpawnPointFilter == null || SpawnPointFilter(spawnPoint));
    }

    private BoatSpawnPoint SelectSpawnPoint()
    {
        lastSpawnBlocked = false;

        // The very first boat always uses the tutorial spawn point.
        // If its lane is not fair yet, wait for it rather than using
        // another spawn point.
        if (!firstSpawnUsed && firstSpawnPoint != null)
        {
            if (!IsSpawnAllowed(firstSpawnPoint))
            {
                lastSpawnBlocked = true;
                return null;
            }

            firstSpawnUsed = true;
            return firstSpawnPoint;
        }

        firstSpawnUsed = true;

        if (spawnPoints == null || spawnPoints.Length == 0)
            return null;

        if (spawnSelection == SpawnSelection.RandomNoRepeat)
        {
            List<BoatSpawnPoint> candidates = new List<BoatSpawnPoint>();

            foreach (BoatSpawnPoint candidate in spawnPoints)
            {
                if (IsSpawnAllowed(candidate) && !candidates.Contains(candidate))
                    candidates.Add(candidate);
            }

            if (candidates.Count == 0)
            {
                lastSpawnBlocked = true;
                return null;
            }

            if (candidates.Count > 1)
                candidates.Remove(lastSpawnPoint);

            if (candidates.Count > 0)
            {
                return candidates[
                    UnityEngine.Random.Range(0, candidates.Count)
                ];
            }
        }

        for (int i = 0; i < spawnPoints.Length; i++)
        {
            int index =
                (nextSpawnPointIndex + i) % spawnPoints.Length;

            BoatSpawnPoint candidate = spawnPoints[index];

            if (candidate == null)
                continue;

            if (!IsSpawnAllowed(candidate))
            {
                lastSpawnBlocked = true;
                continue;
            }

            lastSpawnBlocked = false;

            nextSpawnPointIndex =
                (index + 1) % spawnPoints.Length;

            return candidate;
        }

        if (lastSpawnBlocked)
            return null;

        LogWarning(
            "All spawn point references are empty. " +
            "Using the spawner's Transform."
        );

        return null;
    }

    private void WarnIfFirstWaypointIsTooClose(
        GameObject boat,
        Transform spawnTransform,
        BoatRoute route,
        BoatWaypointMovement movement
    )
    {
        if (!route.TryGetWaypoints(out Transform[] routeWaypoints))
            return;

        int startIndex = route.StartingWaypointIndex;

        if (startIndex < 0 || startIndex >= routeWaypoints.Length)
            return;

        Vector3 spawnPosition = spawnTransform.position;
        Vector3 waypointPosition = routeWaypoints[startIndex].position;

        // Movement ignores vertical differences, so the warning
        // should measure horizontal distance as well.
        spawnPosition.y = 0f;
        waypointPosition.y = 0f;

        float distance = Vector3.Distance(
            spawnPosition,
            waypointPosition
        );

        if (distance <= movement.FirstWaypointReachDistance)
        {
            LogWarning(
                $"The first waypoint of route '{route.name}' is only " +
                $"{distance:F2}m from spawn point '{spawnTransform.name}'. " +
                "The boat may consider it reached immediately. " +
                "Move the waypoint farther away if it should be approached."
            );
        }
    }

    // =========================================================
    // WAYPOINT ACTIONS
    // =========================================================

    private void HandleBoatWaiting(
        BoatEntry entry,
        Transform waypoint
    )
    {
        if (entry.IsEnding || entry.Root == null)
            return;

        Log(
            $"Boat '{entry.Root.name}' is waiting at " +
            $"'{waypoint.name}'."
        );

        BoatWaitingForInstruction?.Invoke(
            entry.Root,
            waypoint
        );
    }

    private void HandleDespawnRequested(
        BoatEntry entry,
        Transform waypoint
    )
    {
        if (entry.IsEnding)
            return;

        entry.IsEnding = true;

        Log(
            $"Boat '{entry.Root.name}' reached despawn point " +
            $"'{waypoint.name}'."
        );

        BoatDespawnRequested?.Invoke(
            entry.Root,
            waypoint
        );

        StartCoroutine(FinishDespawn(entry));
    }

    private IEnumerator FinishDespawn(BoatEntry entry)
    {
        if (successfulExitCleanupDelay > 0f)
        {
            yield return new WaitForSeconds(
                successfulExitCleanupDelay
            );
        }

        if (!activeBoats.Contains(entry))
            yield break;

        RemoveEntry(entry, true);

        QueueRespawn(respawnAfterSuccessfulExit);
    }

    // =========================================================
    // EXTERNAL ROUTE CONTROL
    // =========================================================


    /// <summary>
    /// Adds or removes a movement blocker for every boat currently spawned.
    /// Newly spawned boats inherit all active global blockers.
    /// </summary>
    public void SetGlobalMovementBlocker(
        string blockerId,
        bool blocked)
    {
        if (string.IsNullOrWhiteSpace(blockerId))
        {
            Debug.LogWarning(
                "[BoatSpawner] Global movement blocker ID cannot be empty!",
                this
            );

            return;
        }

        bool changed = blocked
            ? globalMovementBlockers.Add(blockerId)
            : globalMovementBlockers.Remove(blockerId);

        if (!changed)
            return;

        // Apply the change to every currently tracked boat.
        foreach (BoatEntry entry in activeBoats)
        {
            if (entry.Movement == null)
                continue;

            entry.Movement.SetMovementBlocker(
                blockerId,
                blocked
            );
        }

        Log(
            $"Global blocker '{blockerId}' " +
            $"{(blocked ? "ADDED" : "REMOVED")}. " +
            $"Affected boats: {activeBoats.Count}."
        );
    }


    /// <summary>
    /// Assigns a new route to a specific active boat.
    /// Use this for radio instructions and route selection.
    /// </summary>
    public bool AssignRouteToBoat(
        GameObject boat,
        BoatRoute route
    )
    {
        if (boat == null || route == null)
            return false;

        BoatEntry entry = FindEntry(boat);

        if (entry == null || entry.IsEnding)
            return false;

        return entry.ActionHandler != null &&
               entry.ActionHandler.AssignRoute(route);
    }

    /// <summary>
    /// Resumes the current route of a waiting boat.
    /// Only works if the route has remaining waypoints.
    /// </summary>
    public bool ResumeBoatRoute(GameObject boat)
    {
        if (boat == null)
            return false;

        BoatEntry entry = FindEntry(boat);

        if (entry == null || entry.IsEnding)
            return false;

        return entry.ActionHandler != null &&
               entry.ActionHandler.ResumeCurrentRoute();
    }

    private BoatEntry FindEntry(GameObject boat)
    {
        foreach (BoatEntry entry in activeBoats)
        {
            if (entry.Root == boat)
                return entry;
        }

        return null;
    }

    // =========================================================
    // SINKING
    // =========================================================

    private void HandleSinkingCompleted(BoatEntry entry)
    {
        if (entry.IsEnding)
            return;

        entry.IsEnding = true;

        Log($"Boat '{entry.Root.name}' finished sinking.");

        StartCoroutine(FinishSinking(entry));
    }

    private IEnumerator FinishSinking(BoatEntry entry)
    {
        // Allow BoatSinkingController to deactivate its GameObject.
        yield return null;

        if (!activeBoats.Contains(entry))
            yield break;

        RemoveEntry(entry, true);

        QueueRespawn(respawnAfterSinking);
    }

    // =========================================================
    // REMOVAL
    // =========================================================

    private void RemoveEntry(
        BoatEntry entry,
        bool destroyObject
    )
    {
        if (!activeBoats.Remove(entry))
            return;

        if (entry.ActionHandler != null)
        {
            if (entry.DespawnRequestedHandler != null)
            {
                entry.ActionHandler.DespawnRequested -=
                    entry.DespawnRequestedHandler;
            }

            if (entry.WaitingForInstructionHandler != null)
            {
                entry.ActionHandler.WaitingForInstruction -=
                    entry.WaitingForInstructionHandler;
            }
        }

        if (entry.Sinking != null &&
            entry.SinkingCompletedHandler != null)
        {
            entry.Sinking.SinkingCompleted -=
                entry.SinkingCompletedHandler;
        }

        GameObject root = entry.Root;

        Log(
            $"Removed boat '{(root != null ? root.name : "unknown")}'."
        );

        BoatRemoved?.Invoke(root);
        ActiveBoatCountChanged?.Invoke(activeBoats.Count);

        if (destroyObject && root != null)
            Destroy(root);
    }

    public bool DespawnBoat(GameObject boat)
    {
        if (boat == null)
            return false;

        BoatEntry entry = FindEntry(boat);

        if (entry == null)
            return false;

        entry.IsEnding = true;

        RemoveEntry(entry, true);

        return true;
    }

    public void DespawnAllBoats()
    {
        CancelPendingRespawns();

        List<BoatEntry> entries =
            new List<BoatEntry>(activeBoats);

        foreach (BoatEntry entry in entries)
        {
            entry.IsEnding = true;
            RemoveEntry(entry, true);
        }
    }

    // =========================================================
    // RESPAWNING
    // =========================================================

    private void QueueRespawn(bool shouldRespawn)
    {
        if (!shouldRespawn || isShuttingDown)
            return;

        pendingRespawnCount++;

        if (respawnCoroutine == null)
        {
            respawnCoroutine = StartCoroutine(
                RespawnRoutine()
            );
        }
    }

    private IEnumerator RespawnRoutine()
    {
        while (
            pendingRespawnCount > 0 &&
            !isShuttingDown
        )
        {
            if (respawnDelay > 0f)
            {
                yield return new WaitForSeconds(
                    respawnDelay
                );
            }

            if (activeBoats.Count >= maxActiveBoats)
            {
                pendingRespawnCount = 0;
                break;
            }

            // Held back (e.g. during the tutorial): wait, keep it pending.
            while ((respawnsPaused || spawningStopped) && !isShuttingDown)
                yield return null;

            if (activeBoats.Count >= maxActiveBoats)
            {
                pendingRespawnCount = 0;
                break;
            }

            // SpawnBoat() selects the next spawn point and its route.
            GameObject newBoat = SpawnBoat();

            // No lane is fair right now: keep the respawn pending and
            // try again shortly.
            while (newBoat == null && lastSpawnBlocked && !isShuttingDown)
            {
                yield return new WaitForSeconds(blockedSpawnRetryInterval);

                if (activeBoats.Count >= maxActiveBoats)
                    break;

                newBoat = SpawnBoat();
            }

            pendingRespawnCount--;

            if (newBoat == null)
            {
                pendingRespawnCount = 0;
                break;
            }
        }

        respawnCoroutine = null;
    }

    private void CancelPendingRespawns()
    {
        pendingRespawnCount = 0;

        if (respawnCoroutine != null)
        {
            StopCoroutine(respawnCoroutine);
            respawnCoroutine = null;
        }
    }

    // =========================================================
    // DEBUG / CLEANUP
    // =========================================================

    private void Log(string message)
    {
        if (enableDebugLogs)
        {
            Debug.Log(
                $"[BoatSpawner] {message}",
                this
            );
        }
    }

    private void LogWarning(string message)
    {
        if (enableDebugLogs)
        {
            Debug.LogWarning(
                $"[BoatSpawner] {message}",
                this
            );
        }
    }

    private void OnDestroy()
    {
        isShuttingDown = true;
        DespawnAllBoats();
    }
}
