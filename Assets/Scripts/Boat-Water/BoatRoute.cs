
using UnityEngine;

[DisallowMultipleComponent]
public class BoatRoute : MonoBehaviour
{
    // =========================================================
    // ROUTE SETTINGS
    // =========================================================

    [Header("Route Settings")]

    [Tooltip("Index of the first waypoint the boat should move towards.")]
    [SerializeField, Min(0)]
    private int startingWaypointIndex = 0;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    public int StartingWaypointIndex => startingWaypointIndex;

    public int WaypointCount => transform.childCount;

    // =========================================================
    // ROUTE DATA
    // =========================================================

    /// <summary>
    /// Returns direct children in Hierarchy order.
    /// Every direct child represents one waypoint.
    /// </summary>
    public Transform[] GetWaypoints()
    {
        Transform[] waypoints =
            new Transform[transform.childCount];

        for (int i = 0; i < transform.childCount; i++)
        {
            waypoints[i] = transform.GetChild(i);
        }

        return waypoints;
    }

    // =========================================================
    // VALIDATION
    // =========================================================

    public bool TryGetWaypoints(out Transform[] waypoints)
    {
        waypoints = GetWaypoints();

        if (waypoints.Length < 1)
        {
            LogError("A route needs at least 1 waypoint!");
            return false;
        }

        if (startingWaypointIndex < 0 ||
            startingWaypointIndex >= waypoints.Length)
        {
            LogError(
                $"Starting waypoint index {startingWaypointIndex} " +
                "is outside the route."
            );

            return false;
        }

        // Validate waypoint references and actions.
        for (int i = 0; i < waypoints.Length; i++)
        {
            Transform waypoint = waypoints[i];

            if (waypoint == null)
            {
                LogError("A waypoint is missing!");
                return false;
            }

            BoatWaypoint waypointAction =
                waypoint.GetComponent<BoatWaypoint>();

            if (waypointAction == null)
                continue;

            if (waypointAction.Action ==
                BoatWaypointAction.TransitionToRoute)
            {
                if (waypointAction.NextRoute == null)
                {
                    LogError(
                        $"Waypoint '{waypoint.name}' uses " +
                        "TransitionToRoute but has no Next Route!"
                    );

                    return false;
                }
            }

            if (waypointAction.Action ==
                    BoatWaypointAction.Despawn &&
                i < waypoints.Length - 1)
            {
                LogWarning(
                    $"Waypoint '{waypoint.name}' requests despawning, " +
                    "but there are more waypoints after it. " +
                    "Those later waypoints will never be reached."
                );
            }
        }

        // Check how the route ends.
        Transform lastWaypoint = waypoints[waypoints.Length - 1];

        BoatWaypoint lastAction =
            lastWaypoint.GetComponent<BoatWaypoint>();

        if (lastAction == null ||
            lastAction.Action == BoatWaypointAction.Continue)
        {
            LogWarning(
                $"Route ends at '{lastWaypoint.name}' without a " +
                "terminal waypoint action. The boat will stop when " +
                "the route is completed."
            );
        }

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[{gameObject.name}] Route validated. " +
                $"Waypoints: {waypoints.Length}. " +
                $"Starting index: {startingWaypointIndex}.",
                this
            );
        }

        return true;
    }

    // =========================================================
    // GIZMOS
    // =========================================================

    private void OnDrawGizmos()
    {
        if (transform.childCount < 1)
            return;

        Gizmos.color = Color.cyan;

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform current = transform.GetChild(i);

            if (current == null)
                continue;

            Gizmos.DrawSphere(current.position, 0.4f);

            if (i < transform.childCount - 1)
            {
                Transform next = transform.GetChild(i + 1);

                if (next != null)
                {
                    Gizmos.DrawLine(
                        current.position,
                        next.position
                    );
                }
            }
        }
    }

    // =========================================================
    // LOGGING
    // =========================================================

    private void LogError(string message)
    {
        if (enableDebugLogs)
        {
            Debug.LogError(
                $"[{gameObject.name}] {message}",
                this
            );
        }
    }

    private void LogWarning(string message)
    {
        if (enableDebugLogs)
        {
            Debug.LogWarning(
                $"[{gameObject.name}] {message}",
                this
            );
        }
    }

    // =========================================================
    // INSPECTOR VALIDATION
    // =========================================================

    private void OnValidate()
    {
        startingWaypointIndex = Mathf.Max(
            0,
            startingWaypointIndex
        );
    }
}
