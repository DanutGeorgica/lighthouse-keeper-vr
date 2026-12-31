
using System;
using UnityEngine;

[DisallowMultipleComponent]
public class BoatWaypointActionHandler : MonoBehaviour
{
    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    [SerializeField] private BoatWaypointMovement movement;

    // =========================================================
    // MOVEMENT BLOCKERS
    // =========================================================

    [Header("Movement Blockers")]
    [SerializeField]
    private string waitBlockerId =
        "Waypoint.WaitForInstruction";

    [SerializeField]
    private string transitionFailedBlockerId =
        "Waypoint.RouteTransitionFailed";

    [SerializeField]
    private string despawnBlockerId =
        "Waypoint.Despawn";

    // =========================================================
    // RUNTIME STATE
    // =========================================================

    private bool isSubscribed;
    private bool isWaiting;
    private bool despawnRequested;

    private Transform waitingWaypoint;

    public bool IsWaitingForInstruction => isWaiting;

    public bool IsDespawnRequested => despawnRequested;

    public Transform WaitingWaypoint => waitingWaypoint;

    // =========================================================
    // EVENTS
    // =========================================================

    public event Action<Transform> WaitingForInstruction;

    public event Action<Transform> DespawnRequested;

    public event Action<Transform, BoatRoute> RouteTransitioned;

    public event Action<Transform, BoatRoute> RouteTransitionFailed;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        if (movement == null)
        {
            movement = GetComponent<BoatWaypointMovement>();

            if (movement == null)
            {
                movement =
                    GetComponentInParent<BoatWaypointMovement>();
            }
        }

        if (movement == null)
        {
            Debug.LogError(
                "[BoatWaypointActionHandler] " +
                "BoatWaypointMovement could not be found!",
                this
            );
        }
    }

    private void OnEnable()
    {
        Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    public void Configure(BoatWaypointMovement configuredMovement)
    {
        if (configuredMovement == null)
        {
            Debug.LogError(
                "[BoatWaypointActionHandler] " +
                "Cannot configure with a null movement component!",
                this
            );

            return;
        }

        Unsubscribe();

        movement = configuredMovement;

        if (isActiveAndEnabled)
            Subscribe();
    }

    private void Subscribe()
    {
        if (isSubscribed || movement == null)
            return;

        movement.WaypointReached += HandleWaypointReached;

        isSubscribed = true;
    }

    private void Unsubscribe()
    {
        if (!isSubscribed || movement == null)
            return;

        movement.WaypointReached -= HandleWaypointReached;

        isSubscribed = false;
    }

    // =========================================================
    // WAYPOINT ACTIONS
    // =========================================================

    private void HandleWaypointReached(
        int waypointIndex,
        Transform waypoint
    )
    {
        if (waypoint == null || despawnRequested)
            return;

        // A waypoint without this component is treated as Continue.
        BoatWaypoint waypointAction =
            waypoint.GetComponent<BoatWaypoint>();

        if (waypointAction == null)
            return;

        switch (waypointAction.Action)
        {
            case BoatWaypointAction.Continue:

                break;

            case BoatWaypointAction.WaitForInstruction:

                HandleWaitAction(waypoint);
                break;

            case BoatWaypointAction.TransitionToRoute:

                HandleTransitionAction(
                    waypoint,
                    waypointAction.NextRoute
                );

                break;

            case BoatWaypointAction.Despawn:

                HandleDespawnAction(waypoint);
                break;
        }
    }

    // =========================================================
    // WAIT
    // =========================================================

    private void HandleWaitAction(Transform waypoint)
    {
        if (movement == null || isWaiting)
            return;

        isWaiting = true;

        waitingWaypoint = waypoint;

        movement.SetMovementBlocker(
            waitBlockerId,
            true
        );

        if (enableDebugLogs)
            Debug.Log(
                $"[BoatWaypointActionHandler] " +
                $"Boat is waiting at '{waypoint.name}'.",
                this
            );

        WaitingForInstruction?.Invoke(waypoint);
    }

    // =========================================================
    // ROUTE TRANSITION
    // =========================================================

    private void HandleTransitionAction(
        Transform waypoint,
        BoatRoute nextRoute
    )
    {
        if (movement == null)
            return;

        if (nextRoute == null)
        {
            HandleTransitionFailure(
                waypoint,
                null,
                "No Next Route has been assigned."
            );

            return;
        }

        if (enableDebugLogs)
            Debug.Log(
                $"[BoatWaypointActionHandler] " +
                $"Transition requested at '{waypoint.name}'. " +
                $"Next route: '{nextRoute.name}'.",
                this
            );

        if (!AssignRoute(nextRoute))
        {
            HandleTransitionFailure(
                waypoint,
                nextRoute,
                "The next route could not be assigned. " +
                "Check its waypoint configuration."
            );

            return;
        }

        if (enableDebugLogs)
            Debug.Log(
                $"[BoatWaypointActionHandler] " +
                $"Successfully transitioned to '{nextRoute.name}'.",
                this
            );

        RouteTransitioned?.Invoke(
            waypoint,
            nextRoute
        );
    }

    private void HandleTransitionFailure(
        Transform waypoint,
        BoatRoute attemptedRoute,
        string reason
    )
    {
        movement.SetMovementBlocker(
            transitionFailedBlockerId,
            true
        );

        Debug.LogError(
            $"[BoatWaypointActionHandler] Route transition failed " +
            $"at '{waypoint.name}'. {reason}",
            this
        );

        RouteTransitionFailed?.Invoke(
            waypoint,
            attemptedRoute
        );
    }

    // =========================================================
    // DESPAWN
    // =========================================================

    private void HandleDespawnAction(Transform waypoint)
    {
        if (movement == null || despawnRequested)
            return;

        despawnRequested = true;

        movement.SetMovementBlocker(
            despawnBlockerId,
            true
        );

        if (enableDebugLogs)
            Debug.Log(
                $"[BoatWaypointActionHandler] " +
                $"Despawn requested at '{waypoint.name}'.",
                this
            );

        DespawnRequested?.Invoke(waypoint);
    }

    // =========================================================
    // EXTERNAL ROUTE CONTROL
    // =========================================================

    /// <summary>
    /// Assigns a new route and releases waypoint-related blockers.
    /// Use this for radio instructions and automatic transitions.
    /// </summary>
    public bool AssignRoute(BoatRoute route)
    {
        if (movement == null || route == null || despawnRequested)
            return false;

        if (!movement.SetRoute(route))
            return false;

        ClearWaitingState();

        return true;
    }

    /// <summary>
    /// Assigns a route using a waypoint array.
    /// </summary>
    public bool AssignRoute(
        Transform[] waypoints,
        int startingIndex = 0
    )
    {
        if (movement == null || despawnRequested)
            return false;

        if (!movement.SetRoute(waypoints, startingIndex))
            return false;

        ClearWaitingState();

        return true;
    }

    /// <summary>
    /// Resumes the current route after a wait waypoint.
    /// Returns false if the route has no remaining waypoints.
    /// </summary>
    public bool ResumeCurrentRoute()
    {
        if (movement == null || despawnRequested)
            return false;

        // A final waypoint leaves no remaining destination.
        if (movement.IsRouteFinished ||
            movement.CurrentWaypoint == null)
        {
            Debug.LogWarning(
                "[BoatWaypointActionHandler] Cannot resume: " +
                "the current route has no remaining waypoints. " +
                "Assign another route instead.",
                this
            );

            return false;
        }

        ClearWaitingState();

        return true;
    }

    private void ClearWaitingState()
    {
        if (movement != null)
        {
            movement.SetMovementBlocker(
                waitBlockerId,
                false
            );

            movement.SetMovementBlocker(
                transitionFailedBlockerId,
                false
            );
        }

        isWaiting = false;
        waitingWaypoint = null;
    }
}
