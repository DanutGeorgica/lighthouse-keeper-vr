using UnityEngine;

[DisallowMultipleComponent]
public class BoatSpawnPoint : MonoBehaviour
{
    [Header("Initial Route")]
    [SerializeField] private BoatRoute initialRoute;

    [Tooltip(
        "Optional. Waypoint of the initial route the boat heads for first. " +
        "-1 uses the route's own starting waypoint. Lets a spawn point join " +
        "an existing route partway along (e.g. a closer tutorial spawn)."
    )]
    [SerializeField, Min(-1)] private int startingWaypointOverride = -1;

    public BoatRoute InitialRoute => initialRoute;

    public int StartingWaypointOverride => startingWaypointOverride;

    public Transform SpawnTransform => transform;
}
