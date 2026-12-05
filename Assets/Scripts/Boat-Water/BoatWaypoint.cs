
using UnityEngine;

public enum BoatWaypointAction
{
    Continue,
    WaitForInstruction,
    TransitionToRoute,
    Despawn
}

[DisallowMultipleComponent]
public class BoatWaypoint : MonoBehaviour
{
    [Header("Waypoint Action")]
    [SerializeField]
    private BoatWaypointAction action =
        BoatWaypointAction.Continue;

    [Header("Route Transition")]
    [Tooltip("Route to assign when this waypoint is reached. " +
             "Only used when Action is TransitionToRoute.")]
    [SerializeField]
    private BoatRoute nextRoute;

    public BoatWaypointAction Action => action;

    public BoatRoute NextRoute => nextRoute;

    private void OnValidate()
    {
        if (action == BoatWaypointAction.TransitionToRoute &&
            nextRoute == null)
        {
            Debug.LogWarning(
                $"[BoatWaypoint] '{name}' uses TransitionToRoute " +
                "but has no Next Route assigned!",
                this
            );
        }
    }
}
