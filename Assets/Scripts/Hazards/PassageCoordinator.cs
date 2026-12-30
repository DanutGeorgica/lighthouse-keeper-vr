
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps drifting hazards fair.
///
/// Lanes are read from the BoatSpawner's spawn points:
///   approach  = spawn point + its initial route (ending at the waiting point)
///   choices   = the routes the waiting point's radio encounter can assign
///   exits     = the routes those choices transition into
///
/// While a boat is on a lane:
///   1. No hazard may drift INTO its approach or exit corridors.
///   2. Until the player has answered, no hazard may drift into a choice
///      passage if that would leave the lane with no clear passage.
///   3. Once the player has sent the boat down a passage, that passage is
///      reserved: no hazard may drift into it.
/// A hazard already inside a corridor is never pushed out, so sending a
/// boat into a passage that was already blocked still sinks it.
///
/// The spawner only uses a spawn point whose lane is fair right now
/// (approach and exits clear, at least one passage clear). At all times,
/// hazards may not reduce the number of fair lanes below a minimum, so a
/// new boat always has somewhere to spawn.
/// </summary>
[DisallowMultipleComponent]
public class PassageCoordinator : MonoBehaviour
{
    private class Lane
    {
        public BoatSpawnPoint Spawn;

        public NavigationCorridor Approach;

        public readonly List<NavigationCorridor> Choices = new List<NavigationCorridor>();

        public readonly List<NavigationCorridor> Exits = new List<NavigationCorridor>();
    }

    private class ActiveBoat
    {
        public Lane Lane;

        public BoatWaypointMovement Movement;

        public NavigationCorridor Committed;

        // Set once the boat has sailed out of its chosen passage: from
        // then on only the exit needs protecting.
        public bool LeftPassage;
    }

    // =========================================================
    // SETTINGS
    // =========================================================

    [Header("References")]
    [SerializeField] private BoatSpawner spawner;

    [SerializeField] private LighthouseGameManager gameManager;

    [Tooltip("Drifting hazards are collected from this object's children.")]
    [SerializeField] private Transform hazardsRoot;

    [Header("Corridors")]
    [Tooltip(
        "Half-width of every corridor, in metres. A passage counts as " +
        "blocked when a hazard's edge comes this close to the route line."
    )]
    [SerializeField, Min(1f)] private float corridorHalfWidth = 6f;

    [Tooltip(
        "Hazards may never leave fewer than this many lanes usable " +
        "(approach and exit clear, at least one passage clear), so a new " +
        "boat always has somewhere to spawn."
    )]
    [SerializeField, Min(0)] private int minimumFairLanes = 2;

    [Header("Runtime Control")]
    [Tooltip(
        "While true, every drifting hazard stays where it is (the tutorial " +
        "uses this so the first boat has both passages clear)."
    )]
    [SerializeField] private bool hazardsFrozen;

    public bool HazardsFrozen
    {
        get => hazardsFrozen;
        set => hazardsFrozen = value;
    }

    [Header("Debug")]
    [SerializeField] private bool drawGizmos = true;

    [SerializeField] private bool enableDebugLogs = true;

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private int laneCount;

    [SerializeField] private int hazardCount;

    [SerializeField] private string activeLaneInfo = "";

    // =========================================================
    // STATE
    // =========================================================

    private readonly List<Lane> lanes = new List<Lane>();

    private readonly List<HazardDrifter> drifters = new List<HazardDrifter>();

    private readonly Dictionary<GameObject, ActiveBoat> activeBoats =
        new Dictionary<GameObject, ActiveBoat>();

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        if (spawner == null)
            spawner = FindFirstObjectByType<BoatSpawner>();

        BuildLanes();
        CollectDrifters();

        if (spawner != null)
        {
            spawner.SpawnPointFilter = IsLaneFair;
            spawner.BoatSpawned += HandleBoatSpawned;
            spawner.BoatRemoved += HandleBoatRemoved;
        }
    }

    private void Start()
    {
        if (gameManager == null)
            gameManager = LighthouseGameManager.Instance;

        if (gameManager != null)
            gameManager.BoatRadioResponseApplied += HandleBoatAnswered;
    }

    private void OnDestroy()
    {
        if (spawner != null)
        {
            if (spawner.SpawnPointFilter == (System.Func<BoatSpawnPoint, bool>)IsLaneFair)
                spawner.SpawnPointFilter = null;

            spawner.BoatSpawned -= HandleBoatSpawned;
            spawner.BoatRemoved -= HandleBoatRemoved;
        }

        if (gameManager != null)
            gameManager.BoatRadioResponseApplied -= HandleBoatAnswered;
    }

    private void BuildLanes()
    {
        lanes.Clear();

        if (spawner == null)
            return;

        foreach (BoatSpawnPoint spawn in spawner.SpawnPoints)
        {
            if (spawn == null || spawn.InitialRoute == null)
                continue;

            Lane lane = new Lane { Spawn = spawn };

            BoatRoute approach = spawn.InitialRoute;
            lane.Approach = new NavigationCorridor(approach.name, approach);
            lane.Approach.Add(spawn.transform.position);
            lane.Approach.AddRoute(approach);

            Transform[] approachPoints = approach.GetWaypoints();
            Transform waitPoint = approachPoints.Length > 0
                ? approachPoints[approachPoints.Length - 1]
                : null;

            BoatRadioEncounter encounter = waitPoint != null
                ? waitPoint.GetComponent<BoatRadioEncounter>()
                : null;

            if (encounter != null)
            {
                foreach (BoatRoute choice in encounter.GetAssignableRoutes())
                {
                    if (choice == null || lane.Choices.Exists(c => c.Route == choice))
                        continue;

                    NavigationCorridor corridor = new NavigationCorridor(choice.name, choice);
                    corridor.Add(waitPoint.position);
                    corridor.AddRoute(choice);
                    lane.Choices.Add(corridor);

                    BoatRoute exit = GetTransitionRoute(choice);

                    if (exit != null && !lane.Exits.Exists(e => e.Route == exit))
                    {
                        NavigationCorridor exitCorridor = new NavigationCorridor(exit.name, exit);
                        exitCorridor.AddRoute(exit);
                        lane.Exits.Add(exitCorridor);
                    }
                }
            }

            lanes.Add(lane);
        }

        laneCount = lanes.Count;
    }

    private static BoatRoute GetTransitionRoute(BoatRoute route)
    {
        Transform[] points = route.GetWaypoints();

        if (points.Length == 0)
            return null;

        BoatWaypoint last = points[points.Length - 1].GetComponent<BoatWaypoint>();

        return last != null && last.Action == BoatWaypointAction.TransitionToRoute
            ? last.NextRoute
            : null;
    }

    private void CollectDrifters()
    {
        drifters.Clear();

        if (hazardsRoot != null)
            drifters.AddRange(hazardsRoot.GetComponentsInChildren<HazardDrifter>(true));
        else
            drifters.AddRange(FindObjectsByType<HazardDrifter>(FindObjectsInactive.Include, FindObjectsSortMode.None));

        hazardCount = drifters.Count;
    }

    // =========================================================
    // BOAT TRACKING
    // =========================================================

    private void HandleBoatSpawned(GameObject boat)
    {
        Lane lane = FindLaneForBoat(boat);

        if (lane == null)
            return;

        activeBoats[boat] = new ActiveBoat
        {
            Lane = lane,
            Movement = boat.GetComponentInChildren<BoatWaypointMovement>(true)
        };
        UpdateActiveLaneInfo();

        Log($"'{boat.name}' is on lane '{lane.Spawn.name}'.");
    }

    private void HandleBoatRemoved(GameObject boat)
    {
        if (boat != null && activeBoats.Remove(boat))
            UpdateActiveLaneInfo();
    }

    private void HandleBoatAnswered(GameObject boat, BoatRadioResponseOption response)
    {
        if (boat == null || response == null ||
            response.Action != BoatRadioResponseAction.AssignRoute ||
            !activeBoats.TryGetValue(boat, out ActiveBoat active))
        {
            return;
        }

        active.Committed = active.Lane.Choices.Find(c => c.Route == response.RouteToAssign);
        UpdateActiveLaneInfo();

        if (active.Committed != null)
        {
            Log(
                $"'{boat.name}' committed to '{active.Committed.Name}' " +
                $"({(IsBlocked(active.Committed, null, Vector3.zero) ? "BLOCKED" : "clear")})."
            );
        }
    }

    private void Update()
    {
        // Release a passage once its boat has moved on to the exit route.
        foreach (KeyValuePair<GameObject, ActiveBoat> entry in activeBoats)
        {
            ActiveBoat active = entry.Value;

            if (active.Committed == null || active.LeftPassage || active.Movement == null)
                continue;

            Transform waypoint = active.Movement.CurrentWaypoint;

            if (waypoint == null || waypoint.parent == null)
                continue;

            if (active.Lane.Exits.Exists(e => e.Route != null && e.Route.transform == waypoint.parent))
            {
                active.LeftPassage = true;
                UpdateActiveLaneInfo();

                Log($"'{entry.Key.name}' left '{active.Committed.Name}'. Passage released.");
            }
        }
    }

    /// <summary>The lane whose spawn point is closest to where the boat appeared.</summary>
    private Lane FindLaneForBoat(GameObject boat)
    {
        Lane best = null;
        float bestDistance = float.PositiveInfinity;

        foreach (Lane lane in lanes)
        {
            float distance = Vector3.Distance(
                lane.Spawn.transform.position,
                boat.transform.position
            );

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = lane;
            }
        }

        return best;
    }

    // =========================================================
    // RULES
    // =========================================================

    /// <summary>Called by a drifter before every step.</summary>
    public bool IsMoveAllowed(HazardDrifter mover, Vector3 next)
    {
        Vector3 current = mover.Position;
        float radius = mover.Radius;

        // Rule 0: always keep enough lanes usable for new boats.
        if (minimumFairLanes > 0)
        {
            int fairAfter = CountFairLanes(mover, next);

            if (fairAfter < minimumFairLanes &&
                fairAfter < CountFairLanes(null, Vector3.zero))
            {
                return false;
            }
        }

        foreach (ActiveBoat active in activeBoats.Values)
        {
            Lane lane = active.Lane;

            // Rules 1 and 3: never drift INTO protected water.
            foreach (NavigationCorridor exit in lane.Exits)
            {
                if (EntersCorridor(exit, current, next, radius))
                    return false;
            }

            // Out of the passage and on the way out: only the exit matters.
            if (active.LeftPassage)
                continue;

            if (EntersCorridor(lane.Approach, current, next, radius))
                return false;

            if (active.Committed != null)
            {
                if (EntersCorridor(active.Committed, current, next, radius))
                    return false;

                continue;
            }

            // Rule 2: keep at least one passage of the lane clear.
            if (lane.Choices.Count > 0 &&
                CountClear(lane, mover, next) == 0 &&
                CountClear(lane, null, Vector3.zero) > 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Used by the spawner to pick a lane that is fair right now.</summary>
    public bool IsLaneFair(BoatSpawnPoint spawn)
    {
        Lane lane = lanes.Find(l => l.Spawn == spawn);

        // Lanes we know nothing about are always allowed.
        return lane == null || IsLaneFair(lane, null, Vector3.zero);
    }

    private bool IsLaneFair(Lane lane, HazardDrifter mover, Vector3 moverPosition)
    {
        if (IsBlocked(lane.Approach, mover, moverPosition))
            return false;

        foreach (NavigationCorridor exit in lane.Exits)
        {
            if (IsBlocked(exit, mover, moverPosition))
                return false;
        }

        return lane.Choices.Count == 0 || CountClear(lane, mover, moverPosition) > 0;
    }

    private int CountFairLanes(HazardDrifter mover, Vector3 moverPosition)
    {
        int fair = 0;

        foreach (Lane lane in lanes)
        {
            if (IsLaneFair(lane, mover, moverPosition))
                fair++;
        }

        return fair;
    }

    private bool EntersCorridor(NavigationCorridor corridor, Vector3 current, Vector3 next, float radius)
    {
        return corridor != null &&
               !corridor.Contains(current, radius, corridorHalfWidth) &&
               corridor.Contains(next, radius, corridorHalfWidth);
    }

    /// <summary>
    /// Number of clear passages in a lane. If <paramref name="mover"/> is
    /// given, it is evaluated at <paramref name="moverPosition"/> instead
    /// of where it is now.
    /// </summary>
    private int CountClear(Lane lane, HazardDrifter mover, Vector3 moverPosition)
    {
        int clear = 0;

        foreach (NavigationCorridor choice in lane.Choices)
        {
            if (!IsBlocked(choice, mover, moverPosition))
                clear++;
        }

        return clear;
    }

    private bool IsBlocked(NavigationCorridor corridor, HazardDrifter mover, Vector3 moverPosition)
    {
        foreach (HazardDrifter drifter in drifters)
        {
            if (drifter == null || !drifter.isActiveAndEnabled)
                continue;

            Vector3 position = drifter == mover ? moverPosition : drifter.Position;

            if (corridor.Contains(position, drifter.Radius, corridorHalfWidth))
                return true;
        }

        return false;
    }

    // =========================================================
    // DEBUG
    // =========================================================

    private void UpdateActiveLaneInfo()
    {
        List<string> parts = new List<string>();

        foreach (KeyValuePair<GameObject, ActiveBoat> entry in activeBoats)
        {
            parts.Add(
                $"{(entry.Key != null ? entry.Key.name : "?")}: {entry.Value.Lane.Spawn.name}" +
                (entry.Value.Committed != null ? $" -> {entry.Value.Committed.Name}" : "") +
                (entry.Value.LeftPassage ? " (exiting)" : "")
            );
        }

        activeLaneInfo = string.Join(", ", parts);
    }

    /// <summary>Short status of every lane's passages, for testing.</summary>
    public string DescribePassages()
    {
        List<string> parts = new List<string>();

        foreach (Lane lane in lanes)
        {
            List<string> choices = new List<string>();

            foreach (NavigationCorridor choice in lane.Choices)
                choices.Add($"{choice.Name}={(IsBlocked(choice, null, Vector3.zero) ? "BLOCKED" : "clear")}");

            parts.Add($"{lane.Spawn.name}[{string.Join(" ", choices)}]{(IsLaneFair(lane.Spawn) ? "" : " UNFAIR")}");
        }

        return string.Join(" | ", parts);
    }

    private void OnDrawGizmos()
    {
        if (!drawGizmos)
            return;

        if (!Application.isPlaying)
        {
            if (spawner == null)
                spawner = FindFirstObjectByType<BoatSpawner>();

            BuildLanes();
            CollectDrifters();
        }

        foreach (Lane lane in lanes)
        {
            DrawCorridor(lane.Approach, new Color(0.4f, 0.6f, 1f, 0.8f));

            foreach (NavigationCorridor exit in lane.Exits)
                DrawCorridor(exit, new Color(0.4f, 0.6f, 1f, 0.5f));

            foreach (NavigationCorridor choice in lane.Choices)
            {
                Color color = IsBlocked(choice, null, Vector3.zero)
                    ? new Color(1f, 0.2f, 0.2f, 0.9f)
                    : new Color(0.2f, 1f, 0.3f, 0.9f);

                DrawCorridor(choice, color);
            }
        }
    }

    private void DrawCorridor(NavigationCorridor corridor, Color color)
    {
        if (corridor == null)
            return;

        Gizmos.color = color;
        IReadOnlyList<Vector2> points = corridor.Points;

        for (int i = 0; i < points.Count - 1; i++)
        {
            Vector3 a = new Vector3(points[i].x, 4f, points[i].y);
            Vector3 b = new Vector3(points[i + 1].x, 4f, points[i + 1].y);
            Vector3 side = Vector3.Cross(Vector3.up, (b - a).normalized) * corridorHalfWidth;

            Gizmos.DrawLine(a, b);
            Gizmos.DrawLine(a + side, b + side);
            Gizmos.DrawLine(a - side, b - side);
        }
    }

    private void Log(string message)
    {
        if (enableDebugLogs)
            Debug.Log($"[PassageCoordinator] {message}", this);
    }
}
