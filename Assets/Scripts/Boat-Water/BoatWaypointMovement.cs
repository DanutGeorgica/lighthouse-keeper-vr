
using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class BoatWaypointMovement : MonoBehaviour
{
    // =========================================================
    // ROUTE
    // =========================================================

    [Header("Route")]

    [Tooltip("Optional route for standalone use. Runtime-assigned routes take priority.")]
    [SerializeField] private Transform[] waypoints;

    private Transform[] currentRoute;

    private int currentWaypointIndex;
    private int routeStartWaypointIndex;

    private bool routeFinished;
    private int routeVersion;

    // =========================================================
    // MOVEMENT
    // =========================================================

    [Header("Movement")]

    [SerializeField, Min(0f)]
    private float speed = 1.8f;

    [SerializeField, Min(0f)]
    private float turnSpeed = 22f;

    [Tooltip("Arrival distance for ordinary waypoints.")]
    [SerializeField, Min(0.01f)]
    private float waypointReachDistance = 1.5f;

    [Tooltip("Smaller arrival distance used for the first waypoint of each assigned route.")]
    [SerializeField, Min(0.01f)]
    private float firstWaypointReachDistance = 0.5f;

    public float FirstWaypointReachDistance =>
        firstWaypointReachDistance;

    // =========================================================
    // ORIENTATION
    // =========================================================

    [Header("Orientation")]

    [SerializeField] private Transform forwardReference;

    // =========================================================
    // DEBUG
    // =========================================================

    [Header("Debug")]

    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]

    [SerializeField] private bool isMovementBlocked;
    [SerializeField] private bool isRouteAssigned;
    [SerializeField] private bool isRouteFinished;
    [SerializeField] private int runtimeWaypointIndex;
    [SerializeField] private string currentWaypointName;
    [SerializeField] private string activeBlockersInfo;

    // =========================================================
    // MOVEMENT BLOCKERS
    // =========================================================

    private readonly HashSet<string> movementBlockers =
        new HashSet<string>();

    private const string ManualPauseBlocker = "ManualPause";

    public bool IsMovementBlocked =>
        movementBlockers.Count > 0;

    public bool CanMove =>
        !IsMovementBlocked &&
        !routeFinished &&
        currentRoute != null &&
        currentRoute.Length > 0;

    public int CurrentWaypointIndex => currentWaypointIndex;

    public Transform CurrentWaypoint =>
        currentRoute != null &&
        currentWaypointIndex >= 0 &&
        currentWaypointIndex < currentRoute.Length
            ? currentRoute[currentWaypointIndex]
            : null;

    public bool IsRouteFinished => routeFinished;

    public IReadOnlyCollection<string> ActiveMovementBlockers =>
        movementBlockers;

    // =========================================================
    // EVENTS
    // =========================================================

    public event Action<int, Transform> WaypointReached;

    public event Action RouteCompleted;

    public event Action<bool> MovementBlockedChanged;

    public event Action<string, bool> MovementBlockerChanged;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        if (forwardReference == null)
            forwardReference = transform;

        // Do not overwrite a route injected by BoatSpawner
        // before this inactive prefab was activated.
        if (currentRoute == null &&
            waypoints != null &&
            waypoints.Length > 0)
        {
            currentRoute = (Transform[])waypoints.Clone();

            currentWaypointIndex = 0;
            routeStartWaypointIndex = 0;
        }
    }

    private void Start()
    {
        // Runtime assignment may happen after spawning.
        if (currentRoute == null || currentRoute.Length == 0)
        {
            if (enableDebugLogs)
            {
                Debug.Log(
                    "[BoatMovement] Waiting for route assignment.",
                    this
                );
            }

            UpdateRuntimeInformation();
            return;
        }

        if (!ValidateRoute(currentRoute))
        {
            enabled = false;
            return;
        }

        if (currentWaypointIndex < 0 ||
            currentWaypointIndex >= currentRoute.Length)
        {
            Debug.LogError(
                "[BoatMovement] Starting waypoint index is invalid!",
                this
            );

            enabled = false;
            return;
        }

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[BoatMovement] Route started at waypoint " +
                $"{currentWaypointIndex}.",
                this
            );
        }

        UpdateRuntimeInformation();
    }

    // =========================================================
    // MOVEMENT
    // =========================================================

    private void Update()
    {
        UpdateRuntimeInformation();

        if (!CanMove)
            return;

        if (currentWaypointIndex >= currentRoute.Length)
            return;

        Transform target = currentRoute[currentWaypointIndex];

        Vector3 direction = target.position - transform.position;

        // WaterPlaneBoatFollower handles vertical movement.
        direction.y = 0f;

        float reachDistance =
            currentWaypointIndex == routeStartWaypointIndex
                ? firstWaypointReachDistance
                : waypointReachDistance;

        if (direction.magnitude <= reachDistance)
        {
            HandleWaypointReached(target);

            // The action handler may have blocked movement,
            // or another component may have assigned a new route.
            if (!CanMove)
                return;

            if (currentWaypointIndex >= currentRoute.Length)
                return;

            target = currentRoute[currentWaypointIndex];

            direction = target.position - transform.position;
            direction.y = 0f;
        }

        if (direction.sqrMagnitude < 0.001f)
            return;

        Vector3 desiredForward = direction.normalized;

        Vector3 currentForward = GetForwardDirection();

        float angle = Vector3.SignedAngle(
            currentForward,
            desiredForward,
            Vector3.up
        );

        float turnStep = turnSpeed * Time.deltaTime;

        angle = Mathf.Clamp(angle, -turnStep, turnStep);

        transform.rotation =
            Quaternion.AngleAxis(angle, Vector3.up) *
            transform.rotation;

        transform.position +=
            GetForwardDirection() * speed * Time.deltaTime;
    }

    private void HandleWaypointReached(Transform reachedWaypoint)
    {
        int reachedIndex = currentWaypointIndex;

        currentWaypointIndex++;

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[BoatMovement] Reached waypoint {reachedIndex}: " +
                $"{reachedWaypoint.name}.",
                this
            );
        }

        int previousRouteVersion = routeVersion;

        WaypointReached?.Invoke(reachedIndex, reachedWaypoint);

        // A listener may have replaced or cleared the route.
        if (routeVersion != previousRouteVersion)
            return;

        if (currentRoute == null ||
            currentWaypointIndex >= currentRoute.Length)
        {
            routeFinished = true;

            UpdateRuntimeInformation();

            if (enableDebugLogs)
            {
                Debug.Log(
                    "[BoatMovement] Route completed.",
                    this
                );
            }

            RouteCompleted?.Invoke();
        }
    }

    private Vector3 GetForwardDirection()
    {
        Vector3 forward = Vector3.ProjectOnPlane(
            forwardReference.forward,
            Vector3.up
        );

        return forward.normalized;
    }

    // =========================================================
    // ROUTE MANAGEMENT
    // =========================================================

    public bool SetRoute(BoatRoute route)
    {
        if (route == null)
        {
            Debug.LogError(
                "[BoatMovement] Cannot assign a null BoatRoute!",
                this
            );

            return false;
        }

        if (!route.TryGetWaypoints(out Transform[] routeWaypoints))
            return false;

        return SetRoute(
            routeWaypoints,
            route.StartingWaypointIndex
        );
    }

    public bool SetRoute(
        Transform[] newWaypoints,
        int startingIndex = 0)
    {
        if (!ValidateRoute(newWaypoints))
            return false;

        if (startingIndex < 0 ||
            startingIndex >= newWaypoints.Length)
        {
            Debug.LogError(
                "[BoatMovement] Starting waypoint index is invalid!",
                this
            );

            return false;
        }

        currentRoute = (Transform[])newWaypoints.Clone();

        currentWaypointIndex = startingIndex;
        routeStartWaypointIndex = startingIndex;

        routeFinished = false;

        routeVersion++;

        UpdateRuntimeInformation();

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[BoatMovement] New route assigned. " +
                $"Starting at waypoint {startingIndex}.",
                this
            );
        }

        return true;
    }

    public void ClearRoute()
    {
        currentRoute = null;

        currentWaypointIndex = 0;
        routeStartWaypointIndex = 0;

        routeFinished = false;

        routeVersion++;

        UpdateRuntimeInformation();

        if (enableDebugLogs)
        {
            Debug.Log("[BoatMovement] Route cleared.", this);
        }
    }

    private bool ValidateRoute(Transform[] route)
    {
        if (route == null || route.Length < 1)
        {
            Debug.LogError(
                "[BoatMovement] A route needs at least 1 waypoint!",
                this
            );

            return false;
        }

        foreach (Transform point in route)
        {
            if (point == null)
            {
                Debug.LogError(
                    "[BoatMovement] One or more waypoints are missing!",
                    this
                );

                return false;
            }
        }

        return true;
    }

    // =========================================================
    // MOVEMENT CONTROL
    // =========================================================

    public void SetMovementBlocker(string blockerId, bool blocked)
    {
        if (string.IsNullOrWhiteSpace(blockerId))
        {
            Debug.LogWarning(
                "[BoatMovement] Movement blocker ID cannot be empty!",
                this
            );

            return;
        }

        bool wasBlocked = IsMovementBlocked;

        bool changed = blocked
            ? movementBlockers.Add(blockerId)
            : movementBlockers.Remove(blockerId);

        if (!changed)
            return;

        UpdateRuntimeInformation();

        MovementBlockerChanged?.Invoke(blockerId, blocked);

        if (wasBlocked != IsMovementBlocked)
        {
            MovementBlockedChanged?.Invoke(IsMovementBlocked);
        }

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[BoatMovement] Blocker '{blockerId}' " +
                $"{(blocked ? "ADDED" : "REMOVED")}. " +
                $"Movement blocked: {IsMovementBlocked}.",
                this
            );
        }
    }

    public void PauseMovement()
    {
        SetMovementBlocker(ManualPauseBlocker, true);
    }

    public void ResumeMovement()
    {
        SetMovementBlocker(ManualPauseBlocker, false);
    }

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    private void UpdateRuntimeInformation()
    {
        isMovementBlocked = IsMovementBlocked;

        isRouteAssigned =
            currentRoute != null && currentRoute.Length > 0;

        isRouteFinished = routeFinished;

        runtimeWaypointIndex = currentWaypointIndex;

        currentWaypointName =
            CurrentWaypoint != null
                ? CurrentWaypoint.name
                : "None";

        activeBlockersInfo = movementBlockers.Count > 0
            ? string.Join(", ", movementBlockers)
            : "None";
    }

    // =========================================================
    // GIZMOS
    // =========================================================

    private void OnDrawGizmos()
    {
        Transform[] routeToDraw =
            currentRoute != null ? currentRoute : waypoints;

        if (routeToDraw == null || routeToDraw.Length < 1)
            return;

        Gizmos.color = Color.cyan;

        for (int i = 0; i < routeToDraw.Length; i++)
        {
            if (routeToDraw[i] == null)
                continue;

            Gizmos.DrawSphere(routeToDraw[i].position, 0.5f);

            if (i < routeToDraw.Length - 1 &&
                routeToDraw[i + 1] != null)
            {
                Gizmos.DrawLine(
                    routeToDraw[i].position,
                    routeToDraw[i + 1].position
                );
            }
        }
    }

    // =========================================================
    // INSPECTOR VALIDATION
    // =========================================================

    private void OnValidate()
    {
        speed = Mathf.Max(0f, speed);
        turnSpeed = Mathf.Max(0f, turnSpeed);

        waypointReachDistance = Mathf.Max(
            0.01f,
            waypointReachDistance
        );

        firstWaypointReachDistance = Mathf.Max(
            0.01f,
            firstWaypointReachDistance
        );
    }
}
