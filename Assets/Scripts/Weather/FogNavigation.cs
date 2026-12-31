using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// What the foghorn is for. During a fog bank, a boat still approaching
/// the lighthouse (not yet at its waiting point) loses its way and stops,
/// sounding its own horn now and then. A blast of the lighthouse foghorn
/// guides every approaching boat for a while (20 s); without it a stopped
/// boat gives up its bearings and runs aground after 60 s.
///
/// Boats already waiting for a radio answer, or past it, are not affected.
/// The lighthouse foghorn is the control panel button, which calls
/// LighthouseGameManager.TriggerFoghorn (it only sounds with its fuse in).
/// </summary>
[DisallowMultipleComponent]
public class FogNavigation : MonoBehaviour
{
    private const string FogBlocker = "LostInFog";

    private class TrackedBoat
    {
        public GameObject Root;
        public BoatWaypointMovement Movement;
        public BoatSinkingController Sinking;
        public AudioSource Horn;
        public bool ReachedWaitingPoint;
        public bool Stopped;
        public float StoppedTime;
        public float NextHornTime;

        // Rocking and drift while lost (see UpdateDrift).
        public float Seed;
        public float SwayWeight;
        public Quaternion AppliedSway = Quaternion.identity;
        public Vector3 DriftOrigin;
        public Vector3 AppliedDrift;
        public float DriftStartTime;
    }

    [Header("References")]
    [SerializeField] private WeatherSystem weather;

    [SerializeField] private BoatSpawner spawner;

    [Tooltip("Optional. Uses LighthouseGameManager.Instance if empty.")]
    [SerializeField] private LighthouseGameManager gameManager;

    [Header("Rules")]
    [Tooltip("Seconds one foghorn blast keeps approaching boats on course.")]
    [SerializeField, Min(1f)] private float guidanceDuration = 20f;

    [Tooltip("Seconds a stopped boat waits for the foghorn before it runs aground.")]
    [SerializeField, Min(1f)] private float lostAfter = 60f;

    [Header("Boat Horn")]
    [Tooltip("Seconds between the lost boat's own horn calls.")]
    [SerializeField] private Vector2 boatHornInterval = new Vector2(9f, 13f);

    [Tooltip("Optional. A low, distant ship horn is generated if empty.")]
    [SerializeField] private AudioClip boatHornClip;

    [SerializeField, Range(0f, 1f)] private float boatHornVolume = 0.9f;

    [Header("Lost Boat Motion")]
    [Tooltip("Side-to-side roll while lost (degrees).")]
    [SerializeField, Range(0f, 15f)] private float rollAmount = 5f;

    [SerializeField, Min(0.5f)] private float rollPeriod = 4.5f;

    [Tooltip("Bow up/down pitch while lost (degrees).")]
    [SerializeField, Range(0f, 10f)] private float pitchAmount = 2f;

    [SerializeField, Min(0.5f)] private float pitchPeriod = 6.5f;

    [Tooltip("Slow wander of the heading while lost (degrees either way).")]
    [SerializeField, Range(0f, 30f)] private float headingWander = 8f;

    [Tooltip("Furthest a lost boat drifts from where it stopped (metres). " +
             "Kept small so it never leaves its lane.")]
    [SerializeField, Range(0f, 5f)] private float maxDrift = 1.5f;

    [Tooltip("Seconds to settle into the rocking, and to straighten up " +
             "again once guided.")]
    [SerializeField, Min(0.1f)] private float swayEaseIn = 2.5f;

    [SerializeField, Min(0.1f)] private float swayEaseOut = 1.5f;

    [Header("Events")]
    public UnityEvent onBoatLost;
    public UnityEvent onBoatGuided;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private float lastFoghornTime = -9999f;
    [SerializeField] private int stoppedBoats;

    private readonly List<TrackedBoat> boats = new List<TrackedBoat>();

    public bool IsGuiding => Time.time - lastFoghornTime < guidanceDuration;

    public int StoppedBoatCount => stoppedBoats;

    /// <summary>True while at least one boat is stopped, waiting for the foghorn.</summary>
    public bool AnyBoatLost => stoppedBoats > 0;

    /// <summary>
    /// While true, lost boats wait for the foghorn without ever running
    /// aground (the tutorial's foghorn lesson).
    /// </summary>
    public bool GroundingPaused { get; set; }

    /// <summary>True if a boat is still on its way to its waiting point.</summary>
    public bool HasApproachingBoat
    {
        get
        {
            foreach (TrackedBoat boat in boats)
            {
                if (boat.Root == null || boat.ReachedWaitingPoint)
                    continue;

                if (boat.Sinking != null && (boat.Sinking.IsSinking || boat.Sinking.HasSunk))
                    continue;

                return true;
            }

            return false;
        }
    }

    // =========================================================
    // UNITY CALLBACKS
    // =========================================================

    private void Awake()
    {
        if (boatHornClip == null)
            boatHornClip = CreateBoatHornClip();
    }

    private void Start()
    {
        if (gameManager == null)
            gameManager = LighthouseGameManager.Instance;

        if (weather == null || spawner == null || gameManager == null)
        {
            Debug.LogError("[FogNavigation] Missing weather, spawner or GameManager reference.", this);
            enabled = false;
            return;
        }

        spawner.BoatSpawned += HandleBoatSpawned;
        spawner.BoatRemoved += HandleBoatRemoved;
        spawner.BoatWaitingForInstruction += HandleBoatWaiting;
        gameManager.FoghornTriggered += HandleFoghorn;

        for (int i = 0; i < spawner.ActiveBoatCount; i++)
            HandleBoatSpawned(spawner.GetActiveBoat(i));
    }

    private void OnDestroy()
    {
        if (spawner != null)
        {
            spawner.BoatSpawned -= HandleBoatSpawned;
            spawner.BoatRemoved -= HandleBoatRemoved;
            spawner.BoatWaitingForInstruction -= HandleBoatWaiting;
        }

        if (gameManager != null)
            gameManager.FoghornTriggered -= HandleFoghorn;
    }

    private void Update()
    {
        bool fog = weather.IsFogBankActive;
        bool guiding = IsGuiding;
        stoppedBoats = 0;

        for (int i = boats.Count - 1; i >= 0; i--)
        {
            TrackedBoat boat = boats[i];

            if (boat.Root == null)
            {
                boats.RemoveAt(i);
                continue;
            }

            bool sinking = boat.Sinking != null && (boat.Sinking.IsSinking || boat.Sinking.HasSunk);
            bool approaching = !boat.ReachedWaitingPoint && !sinking;
            bool shouldStop = fog && approaching && !guiding;

            SetStopped(boat, shouldStop);

            UpdateDrift(boat, sinking);

            if (!boat.Stopped)
                continue;

            stoppedBoats++;

            if (!GroundingPaused)
                boat.StoppedTime += Time.deltaTime;

            if (Time.time >= boat.NextHornTime)
            {
                if (boat.Horn != null && boatHornClip != null)
                    boat.Horn.PlayOneShot(boatHornClip, boatHornVolume);

                boat.NextHornTime = Time.time + Random.Range(boatHornInterval.x, boatHornInterval.y);
            }

            if (boat.StoppedTime >= lostAfter)
            {
                Log($"{boat.Root.name} lost its bearings in the fog and ran aground.");
                SetStopped(boat, false);

                // Sinks as it is, mid-roll: the sinking takes over the transform.
                ForgetSway(boat);

                if (boat.Sinking != null)
                    boat.Sinking.SinkNow("rocks in the fog");

                onBoatLost?.Invoke();
            }
        }
    }

    // =========================================================
    // EVENTS
    // =========================================================

    private void HandleFoghorn()
    {
        lastFoghornTime = Time.time;

        bool helped = false;

        foreach (TrackedBoat boat in boats)
        {
            if (boat.Stopped)
                helped = true;

            // A fresh blast resets the countdown of every approaching boat.
            boat.StoppedTime = 0f;
        }

        if (helped)
        {
            Log("Foghorn heard. Lost boats are back on course.");
            onBoatGuided?.Invoke();
        }
    }

    private void HandleBoatSpawned(GameObject root)
    {
        if (root == null || Find(root) != null)
            return;

        TrackedBoat boat = new TrackedBoat
        {
            Root = root,
            Movement = root.GetComponentInChildren<BoatWaypointMovement>(),
            Sinking = root.GetComponentInChildren<BoatSinkingController>(),
            Seed = Random.Range(0f, 100f)
        };

        boat.Horn = root.AddComponent<AudioSource>();
        boat.Horn.playOnAwake = false;
        boat.Horn.spatialBlend = 1f;
        boat.Horn.rolloffMode = AudioRolloffMode.Linear;
        boat.Horn.minDistance = 20f;
        boat.Horn.maxDistance = 400f;
        boat.Horn.dopplerLevel = 0f;

        boats.Add(boat);
    }

    private void HandleBoatRemoved(GameObject root)
    {
        TrackedBoat boat = Find(root);

        if (boat != null)
            boats.Remove(boat);
    }

    private void HandleBoatWaiting(GameObject root, Transform waypoint)
    {
        TrackedBoat boat = Find(root);

        if (boat == null)
            return;

        boat.ReachedWaitingPoint = true;
        SetStopped(boat, false);
    }

    private void SetStopped(TrackedBoat boat, bool stopped)
    {
        if (boat.Stopped == stopped)
            return;

        boat.Stopped = stopped;

        if (stopped)
        {
            boat.DriftOrigin = DriftNoise(boat, Time.time);
            boat.AppliedDrift = Vector3.zero;
            boat.DriftStartTime = Time.time;
            boat.StoppedTime = 0f;
            boat.NextHornTime = Time.time + 1.5f;
            Log($"{boat.Root.name} is lost in the fog and has stopped.");
        }

        if (boat.Movement != null)
            boat.Movement.SetMovementBlocker(FogBlocker, stopped);
    }

    // =========================================================
    // LOST BOAT MOTION
    // =========================================================

    /// <summary>
    /// A lost boat rolls and pitches gently, its heading wanders a little
    /// and it drifts slowly, never further than maxDrift from where it
    /// stopped. The sway is an offset on the boat root that is removed
    /// again exactly (eased out once guided). The drift is kept: the
    /// boat simply carries on from where it ended up.
    /// </summary>
    private void UpdateDrift(TrackedBoat boat, bool sinking)
    {
        if (sinking)
        {
            ForgetSway(boat);
            return;
        }

        float target = boat.Stopped ? 1f : 0f;

        if (boat.SwayWeight == target && target == 0f)
            return;

        float ease = boat.Stopped ? swayEaseIn : swayEaseOut;
        boat.SwayWeight = Mathf.MoveTowards(boat.SwayWeight, target, Time.deltaTime / ease);

        float w = Mathf.SmoothStep(0f, 1f, boat.SwayWeight);
        float t = Time.time;

        float roll = rollAmount * Mathf.Sin((t / rollPeriod + boat.Seed) * Mathf.PI * 2f);
        float pitch = pitchAmount * Mathf.Sin((t / pitchPeriod + boat.Seed * 1.7f) * Mathf.PI * 2f);
        float yaw = headingWander * (Mathf.PerlinNoise(boat.Seed, t * 0.06f) * 2f - 1f);

        Quaternion sway = Quaternion.Euler(pitch * w, yaw * w, roll * w);

        // Swap last frame's sway for this frame's. The movement script
        // turns the boat in world space, so this stays exact.
        Transform root = boat.Root.transform;
        root.rotation = root.rotation * Quaternion.Inverse(boat.AppliedSway) * sway;
        boat.AppliedSway = sway;

        if (!boat.Stopped || maxDrift <= 0f)
            return;

        // Drift eases in with the sway, and stays within maxDrift.
        Vector3 drift = DriftNoise(boat, t) - boat.DriftOrigin;
        drift *= Mathf.Clamp01((t - boat.DriftStartTime) / 10f);
        drift = Vector3.ClampMagnitude(drift, maxDrift);

        root.position += drift - boat.AppliedDrift;
        boat.AppliedDrift = drift;
    }

    /// <summary>Slow wandering offset, roughly ±2·maxDrift across.</summary>
    private Vector3 DriftNoise(TrackedBoat boat, float time)
    {
        float s = time * 0.025f;

        return new Vector3(
            Mathf.PerlinNoise(boat.Seed + 31f, s) * 2f - 1f,
            0f,
            Mathf.PerlinNoise(boat.Seed + 67f, s) * 2f - 1f
        ) * (maxDrift * 2f);
    }

    /// <summary>Stops managing the sway without undoing it.</summary>
    private static void ForgetSway(TrackedBoat boat)
    {
        boat.SwayWeight = 0f;
        boat.AppliedSway = Quaternion.identity;
        boat.AppliedDrift = Vector3.zero;
    }

    private TrackedBoat Find(GameObject root)
    {
        foreach (TrackedBoat boat in boats)
        {
            if (boat.Root == root)
                return boat;
        }

        return null;
    }

    // =========================================================
    // SOUND
    // =========================================================

    /// <summary>A long, low ship's horn, two notes a fifth apart.</summary>
    private static AudioClip CreateBoatHornClip()
    {
        const int sampleRate = 22050;
        const float seconds = 1.8f;
        int count = (int)(sampleRate * seconds);
        float[] samples = new float[count];

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)sampleRate;
            float attack = Mathf.Clamp01(t / 0.15f);
            float release = Mathf.Clamp01((seconds - t) / 0.4f);
            float envelope = attack * release;
            float vibrato = 1f + 0.004f * Mathf.Sin(t * Mathf.PI * 2f * 5f);

            float sample = 0f;
            foreach (float f in new[] { 98f, 147f })
            {
                float phase = t * Mathf.PI * 2f * f * vibrato;
                sample += Mathf.Sin(phase) * 0.5f +
                          Mathf.Sin(phase * 2f) * 0.22f +
                          Mathf.Sin(phase * 3f) * 0.12f;
            }

            samples[i] = sample * envelope * 0.45f;
        }

        AudioClip clip = AudioClip.Create("BoatHorn", count, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void Log(string message)
    {
        if (enableDebugLogs)
            Debug.Log("[FogNavigation] " + message, this);
    }
}
