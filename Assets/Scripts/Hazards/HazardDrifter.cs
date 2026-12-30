
using HardArtcore.ShoreLine;
using UnityEngine;

/// <summary>
/// A floating hazard (e.g. a debris field) that drifts slowly between a
/// set of drift points, lingering at each one. It floats on the water
/// and turns slowly.
///
/// Before every step it asks the PassageCoordinator for permission, so
/// it never drifts into water a boat is relying on (see the coordinator
/// for the rules). When refused it simply holds position, which at this
/// speed looks like it is sitting in the current.
///
/// Must be a child of the Debris root so boats that touch it sink.
/// </summary>
[DisallowMultipleComponent]
public class HazardDrifter : MonoBehaviour
{
    // =========================================================
    // DRIFT PATH
    // =========================================================

    [Header("Drift Path")]
    [Tooltip(
        "Points visited in order, looping. Repeat a point (e.g. an " +
        "open-water parking spot) to come back to it between visits."
    )]
    [SerializeField] private Transform[] driftPoints = System.Array.Empty<Transform>();

    [SerializeField, Min(0)] private int startPointIndex;

    [Tooltip("Drift speed in metres per second.")]
    [SerializeField, Min(0.01f)] private float driftSpeed = 0.3f;

    [Tooltip("Seconds spent lingering at each point (random between min and max).")]
    [SerializeField] private Vector2 dwellTime = new Vector2(60f, 120f);

    [Tooltip("Random wait before the very first move, so fields don't move in sync.")]
    [SerializeField] private Vector2 initialDelay = new Vector2(10f, 60f);

    [Tooltip(
        "If the coordinator keeps the hazard from moving for this long, " +
        "it gives up on its current target and drifts on to the next " +
        "point instead (prevents hazards waiting on each other forever)."
    )]
    [SerializeField, Min(1f)] private float maximumHoldTime = 45f;

    // =========================================================
    // HAZARD
    // =========================================================

    [Header("Hazard")]
    [Tooltip("Rough radius of the hazard, in metres, used for corridor checks.")]
    [SerializeField, Min(0.1f)] private float radius = 5f;

    [SerializeField] private PassageCoordinator coordinator;

    // =========================================================
    // FLOATING
    // =========================================================

    [Header("Floating")]
    [SerializeField] private WaterSurface water;

    [SerializeField] private float waterlineOffset = 0.3f;

    [SerializeField, Min(0f)] private float heightSharpness = 4f;

    [Tooltip("Slow turning while drifting, in degrees per second.")]
    [SerializeField] private float spinSpeed = 2f;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private int targetIndex;

    [SerializeField] private bool isDwelling;

    [SerializeField] private bool isHeld;

    [SerializeField] private float timer;

    [SerializeField] private float heldTime;

    private Rigidbody body;

    public float Radius => radius;

    public bool IsHeld => isHeld;

    public bool IsMoving => !isDwelling && !isHeld;

    public Vector3 Position => transform.position;

    // =========================================================
    // UNITY CALLBACKS
    // =========================================================

    private void Awake()
    {
        body = GetComponent<Rigidbody>();

        if (coordinator == null)
            coordinator = FindFirstObjectByType<PassageCoordinator>();

        if (water == null)
            water = FindFirstObjectByType<WaterSurface>();
    }

    private void Start()
    {
        if (driftPoints == null || driftPoints.Length == 0)
        {
            enabled = false;
            return;
        }

        startPointIndex = Mathf.Clamp(startPointIndex, 0, driftPoints.Length - 1);

        Transform start = driftPoints[startPointIndex];

        if (start != null)
            SetHorizontalPosition(start.position);

        // Linger at the start point first, then head for the next one.
        targetIndex = (startPointIndex + 1) % driftPoints.Length;
        isDwelling = true;
        timer = Random.Range(initialDelay.x, Mathf.Max(initialDelay.x, initialDelay.y));
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;

        // Frozen (e.g. during the tutorial): just float in place.
        if (coordinator != null && coordinator.HazardsFrozen)
        {
            Float(deltaTime);
            return;
        }

        if (isDwelling)
        {
            timer -= deltaTime;

            if (timer <= 0f)
                isDwelling = false;
        }
        else
        {
            Drift(deltaTime);
        }

        Float(deltaTime);
    }

    // =========================================================
    // DRIFTING
    // =========================================================

    private void Drift(float deltaTime)
    {
        Transform target = driftPoints[targetIndex];

        if (target == null)
        {
            AdvanceTarget();
            return;
        }

        Vector3 current = transform.position;
        Vector3 goal = new Vector3(target.position.x, current.y, target.position.z);

        Vector3 next = Vector3.MoveTowards(current, goal, driftSpeed * deltaTime);

        isHeld = coordinator != null && !coordinator.IsMoveAllowed(this, next);

        if (isHeld)
        {
            heldTime += deltaTime;

            // Give up on this target and head for the next point.
            if (heldTime >= maximumHoldTime)
            {
                heldTime = 0f;
                AdvanceTarget();
            }

            return;
        }

        heldTime = 0f;

        SetHorizontalPosition(next);

        transform.Rotate(0f, spinSpeed * deltaTime, 0f, Space.World);

        if ((new Vector2(next.x - goal.x, next.z - goal.z)).sqrMagnitude < 0.01f)
        {
            isDwelling = true;
            timer = Random.Range(dwellTime.x, Mathf.Max(dwellTime.x, dwellTime.y));
            AdvanceTarget();
        }
    }

    private void AdvanceTarget()
    {
        targetIndex = (targetIndex + 1) % driftPoints.Length;
    }

    // =========================================================
    // FLOATING
    // =========================================================

    private void Float(float deltaTime)
    {
        if (water == null)
            return;

        Vector3 position = transform.position;
        float targetY = water.SampleHeight(position) + waterlineOffset;

        float blend = heightSharpness <= 0f
            ? 1f
            : 1f - Mathf.Exp(-heightSharpness * deltaTime);

        position.y = Mathf.Lerp(position.y, targetY, blend);
        Move(position);
    }

    private void SetHorizontalPosition(Vector3 world)
    {
        Vector3 position = transform.position;
        position.x = world.x;
        position.z = world.z;
        Move(position);
    }

    private void Move(Vector3 position)
    {
        // Kinematic body: keeps trigger contacts with boats reliable.
        if (body != null && body.isKinematic)
            body.position = position;

        transform.position = position;
    }

    // =========================================================
    // GIZMOS
    // =========================================================

    private void OnDrawGizmos()
    {
        if (driftPoints == null || driftPoints.Length == 0)
            return;

        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.9f);

        for (int i = 0; i < driftPoints.Length; i++)
        {
            Transform a = driftPoints[i];
            Transform b = driftPoints[(i + 1) % driftPoints.Length];

            if (a == null || b == null)
                continue;

            Gizmos.DrawLine(a.position, b.position);
            Gizmos.DrawWireSphere(a.position, radius);
        }
    }
}
