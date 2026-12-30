
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sweep radar shown on a round screen mesh.
///
/// - A sweep line turns once every <see cref="sweepPeriod"/> seconds.
///   A contact's echo is only updated when the sweep passes over it,
///   then fades, so the picture is deliberately approximate.
/// - Boats (from BoatSpawner) are bright echoes, obstacles (children of
///   the obstacles root) are dimmer fixed echoes.
/// - Moving boats leave an echo trail: their previous sweep positions
///   stay as smaller, fading dots, which shows their heading.
/// - The screen is aligned to the room: the top of the screen is the
///   direction the player faces when looking at the radar. North is
///   marked on the rim, using the compass's north.
/// - Range is selected by a knob whose On Position Changed event calls
///   SetRangeStep (0 = shortest range).
/// - Power is controlled by LighthouseGameManager through SetPowered
///   (switch ON and generator running), like the beacon and lights.
///
/// The screen orientation is computed from the screen's world transform,
/// so the radar keeps working if it is moved or rotated.
/// </summary>
[DisallowMultipleComponent]
public class RadarDisplay : MonoBehaviour
{
    // Must match MAX_BLIPS in RadarScreen.shader.
    private const int MaxBlips = 64;

    // Blip type codes sent to the shader in the w component.
    private const float BlipObstacle = 0f;
    private const float BlipBoat = 1f;
    private const float BlipTrailBase = 2f; // 2 + strength (0..1)

    private static readonly int ScreenCenterId = Shader.PropertyToID("_ScreenCenter");
    private static readonly int ScreenRightId = Shader.PropertyToID("_ScreenRight");
    private static readonly int ScreenUpId = Shader.PropertyToID("_ScreenUp");
    private static readonly int ScreenRadiusId = Shader.PropertyToID("_ScreenRadius");
    private static readonly int SweepAngleId = Shader.PropertyToID("_SweepAngle");
    private static readonly int NorthAngleId = Shader.PropertyToID("_NorthAngle");
    private static readonly int RingSpacingId = Shader.PropertyToID("_RingSpacing");
    private static readonly int PowerId = Shader.PropertyToID("_Power");
    private static readonly int EchoFadeId = Shader.PropertyToID("_EchoFade");
    private static readonly int TrailFadeId = Shader.PropertyToID("_TrailFade");
    private static readonly int BlipsId = Shader.PropertyToID("_Blips");
    private static readonly int BlipCountId = Shader.PropertyToID("_BlipCount");

    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("Screen")]
    [Tooltip("Round screen mesh using the Lighthouse/RadarScreen shader.")]
    [SerializeField] private Renderer screenRenderer;

    [Tooltip("Radar body, used to tell the front of the screen from the back.")]
    [SerializeField] private Renderer housingRenderer;

    [Header("World")]
    [Tooltip("Centre of the radar picture (the lighthouse).")]
    [SerializeField] private Transform centre;

    [Tooltip("North is read from the compass so both always agree.")]
    [SerializeField] private CompassNeedle compass;

    [Tooltip("Used only if no compass is assigned.")]
    [SerializeField] private Vector3 fallbackNorth = Vector3.back;

    [Header("Contacts")]
    [SerializeField] private BoatSpawner boatSpawner;

    [Tooltip("Every active child is shown as a fixed obstacle echo.")]
    [SerializeField] private Transform obstaclesRoot;

    // =========================================================
    // RANGE
    // =========================================================

    [Header("Range")]
    [Tooltip("Radius of the picture for each range knob position, in metres.")]
    [SerializeField] private float[] rangeSteps = { 50f, 75f, 100f, 150f, 200f };

    [Tooltip(
        "Optional. Read once at startup so the range matches the knob's " +
        "starting position. Changes afterwards arrive through the knob's " +
        "On Position Changed event calling SetRangeStep."
    )]
    [SerializeField] private KnobEvents rangeKnob;

    [Tooltip("Range step used until the knob reports its position.")]
    [SerializeField, Min(0)] private int defaultRangeStep = 4;

    [Tooltip("Distance between range rings, in metres.")]
    [SerializeField, Min(1f)] private float ringSpacing = 25f;

    // =========================================================
    // SWEEP
    // =========================================================

    [Header("Sweep")]
    [Tooltip("Seconds per full rotation of the sweep.")]
    [SerializeField, Min(0.5f)] private float sweepPeriod = 3f;

    [Tooltip("Time constant of the echo afterglow, in seconds.")]
    [SerializeField, Min(0.1f)] private float echoFadeTime = 1.6f;

    // =========================================================
    // ECHO TRAILS
    // =========================================================

    [Header("Echo Trails")]
    [Tooltip("Previous positions kept per boat. 0 disables trails.")]
    [SerializeField, Range(0, 6)] private int trailLength = 3;

    [Tooltip(
        "A new trail dot is only left once the boat has moved this " +
        "fraction of the current range since the last one (0.06 = 6% of " +
        "the screen radius), so dots stay visibly apart at every range. " +
        "A stopped boat leaves no new dots and its old trail fades away."
    )]
    [SerializeField, Range(0.01f, 0.25f)] private float trailSpacing = 0.06f;

    [Tooltip("Time constant of the trail fade, in seconds.")]
    [SerializeField, Min(0.1f)] private float trailFadeTime = 15f;

    // =========================================================
    // POWER
    // =========================================================

    [Header("Power")]
    [SerializeField, Min(0.01f)] private float warmUpDuration = 2f;

    [SerializeField, Min(0.01f)] private float powerDownDuration = 0.6f;

    [Tooltip("Indicator lamp. Its material is swapped while powered.")]
    [SerializeField] private Renderer powerLamp;

    [SerializeField] private Material powerLampOnMaterial;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private bool isPowered;

    [SerializeField, Range(0f, 1f)] private float powerLevel;

    [SerializeField] private int currentRangeStep;

    [SerializeField] private float currentRange;

    [SerializeField] private int trackedContacts;

    private class Echo
    {
        public Transform Source;

        public bool IsBoat;

        // Drifting hazards also leave a trail, showing which way they move.
        public bool LeavesTrail;

        // Offset from the centre in the display frame, in metres
        // (x = right, y = up the screen), captured by the sweep.
        public Vector2 Offset;

        public float HitTime;

        public bool HasBeenSeen;

        // Older sweep positions, newest first (boats only).
        public readonly List<TrailPoint> Trail = new List<TrailPoint>();

        // Where the next trail dot will be dropped, once the boat has
        // moved far enough away from it.
        public TrailPoint Anchor;

        public bool HasAnchor;
    }

    private struct TrailPoint
    {
        public Vector2 Offset;

        public float Time;
    }

    private readonly Dictionary<Transform, Echo> echoes =
        new Dictionary<Transform, Echo>();

    private readonly List<Transform> staleEchoes = new List<Transform>();

    private readonly Vector4[] blipData = new Vector4[MaxBlips];

    private MaterialPropertyBlock propertyBlock;

    private Material powerLampOffMaterial;

    private float sweepAngle;

    private bool rangeInitialized;

    public bool IsPowered => isPowered;

    public float CurrentRange => currentRange;

    // =========================================================
    // RANGE API (wired to the range knob's On Position Changed)
    // =========================================================

    /// <summary>
    /// Selects a range from <see cref="rangeSteps"/> (0 = shortest).
    /// </summary>
    public void SetRangeStep(int step)
    {
        if (rangeSteps == null || rangeSteps.Length == 0)
            return;

        currentRangeStep = Mathf.Clamp(step, 0, rangeSteps.Length - 1);
        currentRange = Mathf.Max(1f, rangeSteps[currentRangeStep]);
    }

    // =========================================================
    // POWER API (called by LighthouseGameManager)
    // =========================================================

    public void SetPowered(bool powered)
    {
        isPowered = powered;

        if (powerLamp != null && powerLampOnMaterial != null)
        {
            powerLamp.sharedMaterial = powered
                ? powerLampOnMaterial
                : powerLampOffMaterial;
        }

        // A fresh start shows an empty screen until the sweep
        // finds the contacts again.
        if (powered && powerLevel <= 0f)
            echoes.Clear();
    }

    // =========================================================
    // UNITY CALLBACKS
    // =========================================================

    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();

        if (powerLamp != null)
            powerLampOffMaterial = powerLamp.sharedMaterial;

        if (screenRenderer == null)
        {
            Debug.LogError("[Radar] Screen renderer is not assigned.", this);
            enabled = false;
        }
    }

    private void Start()
    {
        // Draw the dark screen until the GameManager powers it.
        PushToShader(Vector3.zero, Vector3.right, Vector3.up, 1f, 0, 0f);
    }

    private void Update()
    {
        UpdatePowerLevel();

        // First frame: match the knob's starting position. Every Start
        // (including KnobEvents.Start) has run before the first Update.
        if (!rangeInitialized)
        {
            rangeInitialized = true;

            SetRangeStep(rangeKnob != null
                ? rangeKnob.CurrentPosition
                : defaultRangeStep);
        }

        if (!TryGetScreenFrame(
                out Vector3 screenCenter,
                out Vector3 screenRight,
                out Vector3 screenUp,
                out float screenRadius,
                out Vector3 displayRight,
                out Vector3 displayForward))
        {
            return;
        }

        float previousSweep = sweepAngle;

        // The sweep only turns while the set has power.
        if (powerLevel > 0f)
        {
            sweepAngle = Mathf.Repeat(
                sweepAngle + Mathf.PI * 2f * Time.deltaTime / sweepPeriod,
                Mathf.PI * 2f
            );

            UpdateContacts(previousSweep, displayRight, displayForward);
        }

        int blipCount = BuildBlips();

        float northAngle = GetNorthAngle(displayRight, displayForward);

        PushToShader(
            screenCenter,
            screenRight,
            screenUp,
            screenRadius,
            blipCount,
            northAngle
        );
    }

    // =========================================================
    // POWER
    // =========================================================

    private void UpdatePowerLevel()
    {
        float rate = isPowered
            ? Time.deltaTime / warmUpDuration
            : -Time.deltaTime / powerDownDuration;

        powerLevel = Mathf.Clamp01(powerLevel + rate);
    }

    // =========================================================
    // SCREEN FRAME
    // =========================================================

    /// <summary>
    /// Works out the screen's centre, size and on-screen axes from its
    /// transform and bounds, and the matching horizontal directions in
    /// the world ("up the screen" = away from the viewer).
    /// </summary>
    private bool TryGetScreenFrame(
        out Vector3 screenCenter,
        out Vector3 screenRight,
        out Vector3 screenUp,
        out float screenRadius,
        out Vector3 displayRight,
        out Vector3 displayForward)
    {
        Bounds worldBounds = screenRenderer.bounds;
        screenCenter = worldBounds.center;

        // The disc is flat: its thinnest local axis is its normal.
        Bounds localBounds = screenRenderer.localBounds;
        Vector3 extents = localBounds.extents;

        Vector3 localNormal;
        float localRadius;

        if (extents.x <= extents.y && extents.x <= extents.z)
        {
            localNormal = Vector3.right;
            localRadius = Mathf.Max(extents.y, extents.z);
        }
        else if (extents.y <= extents.x && extents.y <= extents.z)
        {
            localNormal = Vector3.up;
            localRadius = Mathf.Max(extents.x, extents.z);
        }
        else
        {
            localNormal = Vector3.forward;
            localRadius = Mathf.Max(extents.x, extents.y);
        }

        Transform screenTransform = screenRenderer.transform;

        Vector3 normal = screenTransform
            .TransformDirection(localNormal)
            .normalized;

        screenRadius = screenTransform
            .TransformVector(localNormal == Vector3.right
                ? Vector3.up * localRadius
                : Vector3.right * localRadius)
            .magnitude;

        // Point the normal out of the front of the radar.
        Vector3 bodyCenter = housingRenderer != null
            ? housingRenderer.bounds.center
            : transform.position;

        if (Vector3.Dot(normal, screenCenter - bodyCenter) < 0f)
            normal = -normal;

        // On-screen "up": world up projected onto the screen plane.
        screenUp = Vector3.ProjectOnPlane(Vector3.up, normal);

        if (screenUp.sqrMagnitude < 0.0001f)
        {
            // Screen facing straight up: use the radar's facing instead.
            screenUp = Vector3.ProjectOnPlane(-transform.forward, normal);
        }

        screenUp.Normalize();

        // The viewer looks along -normal.
        screenRight = Vector3.Cross(screenUp, -normal).normalized;

        // Horizontal world direction that appears at the top of the
        // screen: straight ahead for someone looking at the radar.
        displayForward = Vector3.ProjectOnPlane(-normal, Vector3.up);

        if (displayForward.sqrMagnitude < 0.0001f)
            displayForward = Vector3.ProjectOnPlane(screenUp, Vector3.up);

        displayForward.Normalize();

        displayRight = Vector3.Cross(Vector3.up, displayForward).normalized;

        return screenRadius > 0f;
    }

    // =========================================================
    // CONTACTS
    // =========================================================

    private void UpdateContacts(
        float previousSweep,
        Vector3 displayRight,
        Vector3 displayForward)
    {
        Vector3 origin = centre != null ? centre.position : transform.position;

        float sweepStep = Mathf.Repeat(
            sweepAngle - previousSweep,
            Mathf.PI * 2f
        );

        trackedContacts = 0;

        if (boatSpawner != null)
        {
            for (int i = 0; i < boatSpawner.ActiveBoatCount; i++)
            {
                GameObject boat = boatSpawner.GetActiveBoat(i);

                if (boat != null && boat.activeInHierarchy)
                {
                    ScanContact(boat.transform, true, origin,
                        displayRight, displayForward,
                        previousSweep, sweepStep);
                }
            }
        }

        if (obstaclesRoot != null)
        {
            foreach (Transform obstacle in obstaclesRoot)
            {
                if (obstacle.gameObject.activeInHierarchy)
                {
                    ScanContact(obstacle, false, origin,
                        displayRight, displayForward,
                        previousSweep, sweepStep);
                }
            }
        }

        RemoveStaleEchoes();
    }

    private void ScanContact(
        Transform source,
        bool isBoat,
        Vector3 origin,
        Vector3 displayRight,
        Vector3 displayForward,
        float previousSweep,
        float sweepStep)
    {
        trackedContacts++;

        Vector3 offset = source.position - origin;
        offset.y = 0f;

        Vector2 displayOffset = new Vector2(
            Vector3.Dot(offset, displayRight),
            Vector3.Dot(offset, displayForward)
        );

        // Bearing measured clockwise from the top of the screen,
        // the same convention the shader uses for the sweep.
        float bearing = Mathf.Repeat(
            Mathf.Atan2(displayOffset.x, displayOffset.y),
            Mathf.PI * 2f
        );

        float sincePrevious = Mathf.Repeat(
            bearing - previousSweep,
            Mathf.PI * 2f
        );

        bool sweptThisFrame = sincePrevious > 0f &&
                              sincePrevious <= sweepStep;

        if (!echoes.TryGetValue(source, out Echo echo))
        {
            echo = new Echo
            {
                Source = source,
                IsBoat = isBoat,
                LeavesTrail = isBoat || source.GetComponent<HazardDrifter>() != null
            };
            echoes.Add(source, echo);
        }

        if (sweptThisFrame)
        {
            echo.Offset = displayOffset;
            echo.HitTime = Time.time;
            echo.HasBeenSeen = true;

            if (echo.LeavesTrail)
                UpdateTrail(echo);
        }
    }

    /// <summary>
    /// Called each time the sweep refreshes a boat. The anchor marks
    /// where the boat was when the last dot was dropped; once the boat
    /// has moved far enough from it (however many sweeps that takes),
    /// the anchor becomes a trail dot and a new anchor is set at the
    /// boat's current echo. A stopped boat never moves away from its
    /// anchor, so it adds no dots and its old trail fades out.
    /// </summary>
    private void UpdateTrail(Echo echo)
    {
        if (trailLength <= 0)
        {
            echo.Trail.Clear();
            return;
        }

        TrailPoint current = new TrailPoint
        {
            Offset = echo.Offset,
            Time = echo.HitTime
        };

        if (!echo.HasAnchor)
        {
            echo.Anchor = current;
            echo.HasAnchor = true;
            return;
        }

        // Spacing in metres for the current range.
        float minimumSpacing = trailSpacing * Mathf.Max(1f, currentRange);

        if (Vector2.Distance(echo.Anchor.Offset, current.Offset) < minimumSpacing)
            return;

        echo.Trail.Insert(0, echo.Anchor);

        while (echo.Trail.Count > trailLength)
            echo.Trail.RemoveAt(echo.Trail.Count - 1);

        echo.Anchor = current;
    }

    private void RemoveStaleEchoes()
    {
        staleEchoes.Clear();

        float maximumAge = echoFadeTime * 6f;

        foreach (KeyValuePair<Transform, Echo> entry in echoes)
        {
            Transform source = entry.Key;

            bool sourceGone = source == null ||
                              !source.gameObject.activeInHierarchy;

            // A removed boat's last echo stays until it fades out.
            if (sourceGone &&
                Time.time - entry.Value.HitTime > maximumAge)
            {
                staleEchoes.Add(source);
            }
        }

        foreach (Transform source in staleEchoes)
            echoes.Remove(source);
    }

    private int BuildBlips()
    {
        int count = 0;

        float maximumAge = echoFadeTime * 6f;

        // Pass 1: current echoes (boats and obstacles) come first, so
        // trails never push a real contact out of the blip budget.
        foreach (Echo echo in echoes.Values)
        {
            if (count >= MaxBlips)
                break;

            if (!echo.HasBeenSeen)
                continue;

            float age = Time.time - echo.HitTime;

            if (age > maximumAge)
                continue;

            TryAddBlip(
                ref count,
                echo.Offset,
                age,
                echo.IsBoat ? BlipBoat : BlipObstacle
            );
        }

        // Pass 2: echo trails, newest dot strongest.
        float maximumTrailAge = trailFadeTime * 4f;

        foreach (Echo echo in echoes.Values)
        {
            for (int i = 0; i < echo.Trail.Count; i++)
            {
                if (count >= MaxBlips)
                    break;

                TrailPoint point = echo.Trail[i];
                float age = Time.time - point.Time;

                if (age > maximumTrailAge)
                    continue;

                // 1 for the newest dot, stepping down for older ones
                // (3 dots: 1, 0.75, 0.5).
                float strength = 1f - (float)i / (trailLength + 1);

                TryAddBlip(
                    ref count,
                    point.Offset,
                    age,
                    BlipTrailBase + Mathf.Clamp(strength, 0f, 0.999f)
                );
            }
        }

        for (int i = count; i < MaxBlips; i++)
            blipData[i] = Vector4.zero;

        return count;
    }

    private void TryAddBlip(
        ref int count,
        Vector2 offsetMetres,
        float age,
        float type)
    {
        if (count >= MaxBlips)
            return;

        Vector2 normalized = offsetMetres / currentRange;

        // Slightly beyond the rim is still drawn (clipped by the
        // shader) so echoes do not pop at the edge.
        if (normalized.sqrMagnitude > 1.1f * 1.1f)
            return;

        blipData[count++] = new Vector4(
            normalized.x,
            normalized.y,
            age,
            type
        );
    }

    private float GetNorthAngle(Vector3 displayRight, Vector3 displayForward)
    {
        Vector3 north = compass != null ? compass.WorldNorth : fallbackNorth;
        north.y = 0f;

        if (north.sqrMagnitude < 0.0001f)
            north = Vector3.forward;

        return Mathf.Repeat(
            Mathf.Atan2(
                Vector3.Dot(north, displayRight),
                Vector3.Dot(north, displayForward)
            ),
            Mathf.PI * 2f
        );
    }

    // =========================================================
    // SHADER
    // =========================================================

    private void PushToShader(
        Vector3 screenCenter,
        Vector3 screenRight,
        Vector3 screenUp,
        float screenRadius,
        int blipCount,
        float northAngle)
    {
        screenRenderer.GetPropertyBlock(propertyBlock);

        propertyBlock.SetVector(ScreenCenterId, screenCenter);
        propertyBlock.SetVector(ScreenRightId, screenRight);
        propertyBlock.SetVector(ScreenUpId, screenUp);
        propertyBlock.SetFloat(ScreenRadiusId, screenRadius);
        propertyBlock.SetFloat(SweepAngleId, sweepAngle);
        propertyBlock.SetFloat(NorthAngleId, northAngle);
        propertyBlock.SetFloat(
            RingSpacingId,
            ringSpacing / Mathf.Max(1f, currentRange)
        );
        propertyBlock.SetFloat(PowerId, Mathf.SmoothStep(0f, 1f, powerLevel));
        propertyBlock.SetFloat(EchoFadeId, echoFadeTime);
        propertyBlock.SetFloat(TrailFadeId, trailFadeTime);
        propertyBlock.SetVectorArray(BlipsId, blipData);
        propertyBlock.SetInt(BlipCountId, blipCount);

        screenRenderer.SetPropertyBlock(propertyBlock);
    }
}
