using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// How much of the generator's power is in use. The beacon (more when it turns
/// faster), the radar, the interior lights and any extra equipment (SetConsumer)
/// add up; above the limit the
/// generator strains, and if that goes on for too long it stalls.
///
/// - The stall is the normal GeneratorMalfunction fault, so the lamp, the cord
///   pulls and the repair work as usual.
/// - While automatic faults are paused (tutorial, shift report) nothing strains.
/// - The radio has its own battery and doesn't count.
/// - The throttle lever trades fuel for power: the load is shown as a share of
///   what the generator can give at the current throttle.
/// </summary>
[DisallowMultipleComponent]
public class PowerLoad : MonoBehaviour
{
    [Serializable] public class FloatEvent : UnityEvent<float> { }
    [Serializable] public class BoolEvent : UnityEvent<bool> { }

    [Header("References")]
    [Tooltip("Optional. Uses LighthouseGameManager.Instance if empty.")]
    [SerializeField] private LighthouseGameManager gameManager;

    [Tooltip("Dim now and then while the generator strains.")]
    [SerializeField] private Light[] flickeringLights;

    [Header("Load (1 = the end of the dial)")]
    [Tooltip("At the beacon's starting speed.")]
    [SerializeField, Range(0f, 1f)] private float beaconLoad = 0.45f;

    [Tooltip("Added per step above the starting speed, taken off per step below it.")]
    [SerializeField, Range(0f, 0.2f)] private float beaconLoadPerSpeedStep = 0.06f;

    [SerializeField, Range(0, 6)] private int beaconStartingSpeedStep = 3;

    [SerializeField, Range(0f, 1f)] private float radarLoad = 0.25f;

    [SerializeField, Range(0f, 1f)] private float interiorLightsLoad = 0.2f;

    [Header("Throttle (low, normal, high)")]
    [Tooltip("The power the generator can give in each notch of the lever. 1 = the loads above as they are.")]
    [SerializeField] private float[] throttlePower = { 0.85f, 1f, 1.25f };

    [Tooltip("The fuel it uses in each notch. 1 = the Game Manager's consumption.")]
    [SerializeField] private float[] throttleFuelUse = { 0.6f, 1f, 1.75f };

    [SerializeField, Range(0f, 1f)] private float revVolume = 0.6f;

    [Header("Overload")]
    [Tooltip("The start of the dial's red part.")]
    [SerializeField, Range(0f, 1f)] private float limit = 0.8f;

    [Tooltip("Seconds above the limit before the generator stalls.")]
    [SerializeField, Min(1f)] private float secondsToStall = 45f;

    [Tooltip("Seconds below the limit to recover completely.")]
    [SerializeField, Min(1f)] private float secondsToRecover = 20f;

    [SerializeField] private string stallFaultId = "GeneratorMalfunction";

    [Header("Strain Effects")]
    [Tooltip("Seconds between two dips of the lights: at first, and just before the stall.")]
    [SerializeField] private Vector2 dipInterval = new Vector2(4f, 1f);

    [SerializeField, Range(0f, 1f)] private float dipDepth = 0.55f;

    [Tooltip("Optional. A labouring engine is generated if empty.")]
    [SerializeField] private AudioClip strainClip;

    [SerializeField, Range(0f, 1f)] private float strainVolume = 0.5f;

    [Header("Events")]
    [Tooltip("The load, 0-1, whenever it changes.")]
    public FloatEvent onLoadChanged = new FloatEvent();

    [Tooltip("The fuel in the tank, 0-1, whenever it changes.")]
    public FloatEvent onFuelChanged = new FloatEvent();

    [Tooltip("How close the generator is to stalling, 0-1.")]
    public FloatEvent onStrainChanged = new FloatEvent();

    [Tooltip("The generator starts or stops giving power.")]
    public BoolEvent onPoweredChanged = new BoolEvent();

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private float load;
    [SerializeField] private float strain;
    [SerializeField] private bool isOverloaded;
    [SerializeField] private int throttle = 1;

    private readonly Dictionary<UnityEngine.Object, Vector2> consumers =
        new Dictionary<UnityEngine.Object, Vector2>();
    private float consumersLoad;

    private float[] normalIntensities;
    private AudioSource audioSource;
    private AudioSource revSource;
    private AudioClip revUpClip;
    private AudioClip revDownClip;
    private float sentFuel = -1f;
    private float sentStrain = -1f;
    private bool sentPowered;
    private bool hasSentState;
    private float nextDipTime;
    private float dipStartTime = -10f;
    private bool lightsChanged;

    private const float DipDuration = 0.35f;

    public float Load => load;

    public bool IsOverloaded => isOverloaded;

    /// <summary>0 = low, 1 = normal, 2 = high.</summary>
    public int Throttle => throttle;

    /// <summary>0 = fine, 1 = stalls.</summary>
    public float Strain => strain;

    /// <summary>The tutorial's lesson shows the strain, but it can't stall the generator.</summary>
    public bool Demonstrating { get; set; }

    // =========================================================
    // UNITY CALLBACKS
    // =========================================================

    private void Awake()
    {
        normalIntensities = new float[flickeringLights.Length];
        for (int i = 0; i < flickeringLights.Length; i++)
            normalIntensities[i] = flickeringLights[i] != null ? flickeringLights[i].intensity : 0f;

        audioSource = CreateSource();
        audioSource.loop = true;
        audioSource.clip = strainClip != null ? strainClip : CreateStrainClip();

        revSource = CreateSource();
        revUpClip = CreateRevClip("GeneratorRevUp", 42f, 68f);
        revDownClip = CreateRevClip("GeneratorRevDown", 62f, 38f);
    }

    private AudioSource CreateSource()
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 1.5f;
        source.maxDistance = 18f;
        return source;
    }

    private void Start()
    {
        if (gameManager == null)
            gameManager = LighthouseGameManager.Instance;

        if (gameManager == null)
        {
            Debug.LogError("[PowerLoad] No LighthouseGameManager found.", this);
            enabled = false;
        }
    }

    private void Update()
    {
        UpdateLoad();
        UpdateStrain();
        SendChanges();
        UpdateEffects();
    }

    private void OnDisable()
    {
        RestoreLights();

        if (audioSource != null)
            audioSource.Stop();
    }

    // =========================================================
    // THROTTLE
    // =========================================================

    /// <summary>Wired to the throttle lever: 0 = low, 1 = normal, 2 = high.</summary>
    public void SetThrottle(int notch)
    {
        notch = Mathf.Clamp(notch, 0, Mathf.Min(throttlePower.Length, throttleFuelUse.Length) - 1);

        if (notch == throttle)
            return;

        bool up = notch > throttle;
        throttle = notch;
        gameManager.GeneratorFuelUseMultiplier = throttleFuelUse[throttle];

        if (gameManager.IsGeneratorRunning)
        {
            revSource.Stop();
            revSource.PlayOneShot(up ? revUpClip : revDownClip, revVolume);
        }

        Log($"Throttle {throttle}: power x{throttlePower[throttle]:F2}, fuel x{throttleFuelUse[throttle]:F2}.");
    }

    // =========================================================
    // LOAD
    // =========================================================

    /// <summary>
    /// Extra equipment on the generator, such as the buoy lights. Call it with
    /// 0 and 0 when it is switched off or has no power.
    /// </summary>
    public void SetConsumer(UnityEngine.Object owner, float ownLoad, float fuelPerMinute)
    {
        consumers[owner] = new Vector2(ownLoad, fuelPerMinute);

        Vector2 sum = Vector2.zero;
        foreach (Vector2 consumer in consumers.Values)
            sum += consumer;

        consumersLoad = sum.x;
        gameManager.ExtraFuelConsumptionPerMinute = sum.y;
    }

    private void UpdateLoad()
    {
        float total = 0f;

        if (gameManager.IsGeneratorRunning)
        {
            if (gameManager.IsBeaconPowered)
            {
                int steps = gameManager.CurrentBeaconSpeedStep - beaconStartingSpeedStep;
                total += Mathf.Max(0f, beaconLoad + steps * beaconLoadPerSpeedStep);
            }

            if (gameManager.IsRadarPowered)
                total += radarLoad;

            if (gameManager.AreInteriorLightsPowered)
                total += interiorLightsLoad;

            total += consumersLoad;

            total /= Mathf.Max(0.1f, throttlePower[throttle]);
        }

        if (hasSentState && Mathf.Approximately(total, load))
            return;

        bool wasOverloaded = isOverloaded;

        load = total;
        isOverloaded = load > limit + 0.001f;
        onLoadChanged?.Invoke(Mathf.Clamp01(load));

        if (isOverloaded != wasOverloaded)
            Log(isOverloaded ? $"Overloaded ({load:P0})." : $"Load is fine again ({load:P0}).");
    }

    private void UpdateStrain()
    {
        // Same rule as the random faults: none during the tutorial or the shift report.
        if (gameManager.AutomaticFaultsPaused)
        {
            strain = Demonstrating && isOverloaded ? 0.5f : 0f;
            return;
        }

        if (!gameManager.IsGeneratorRunning)
        {
            strain = 0f;
            return;
        }

        strain = isOverloaded
            ? strain + Time.deltaTime / secondsToStall
            : strain - Time.deltaTime / secondsToRecover;
        strain = Mathf.Clamp01(strain);

        if (strain < 1f)
            return;

        strain = 0f;
        Log("Overloaded for too long. The generator stalls.");
        gameManager.TriggerFault(stallFaultId);
    }

    private void SendChanges()
    {
        bool powered = gameManager.IsGeneratorRunning;

        if (!hasSentState || powered != sentPowered)
        {
            sentPowered = powered;
            onPoweredChanged?.Invoke(powered);
        }

        float fuel = gameManager.GeneratorFuelPercentage;

        if (!hasSentState || Mathf.Abs(fuel - sentFuel) > 0.001f)
        {
            sentFuel = fuel;
            onFuelChanged?.Invoke(fuel);
        }

        if (!Mathf.Approximately(strain, sentStrain))
        {
            sentStrain = strain;
            onStrainChanged?.Invoke(strain);
        }

        hasSentState = true;
    }

    // =========================================================
    // EFFECTS
    // =========================================================

    private void UpdateEffects()
    {
        bool straining = isOverloaded && strain > 0f;

        if (straining)
        {
            if (!audioSource.isPlaying)
                audioSource.Play();

            audioSource.volume = strainVolume * Mathf.Lerp(0.35f, 1f, strain);
            audioSource.pitch = Mathf.Lerp(1f, 0.8f, strain);

            // Single soft dips, never faster than about one a second.
            if (Time.time >= nextDipTime)
            {
                dipStartTime = Time.time;
                nextDipTime = Time.time +
                    Mathf.Lerp(dipInterval.x, dipInterval.y, strain) * UnityEngine.Random.Range(0.8f, 1.3f);
            }
        }
        else if (audioSource.isPlaying)
        {
            audioSource.Stop();
        }

        float t = (Time.time - dipStartTime) / DipDuration;

        if (straining && t < 1f)
        {
            float brightness = 1f - dipDepth * Mathf.Sin(t * Mathf.PI);

            for (int i = 0; i < flickeringLights.Length; i++)
            {
                if (flickeringLights[i] != null)
                    flickeringLights[i].intensity = normalIntensities[i] * brightness;
            }

            lightsChanged = true;
        }
        else
        {
            RestoreLights();
        }
    }

    private void RestoreLights()
    {
        if (!lightsChanged)
            return;

        lightsChanged = false;

        for (int i = 0; i < flickeringLights.Length; i++)
        {
            if (flickeringLights[i] != null)
                flickeringLights[i].intensity = normalIntensities[i];
        }
    }

    /// <summary>A low engine drone that swells and sags. Loops without a click.</summary>
    private static AudioClip CreateStrainClip()
    {
        const int rate = 22050;
        float[] data = new float[rate * 2];

        for (int i = 0; i < data.Length; i++)
        {
            // Whole numbers of cycles in two seconds.
            float t = i / (float)rate * 2f * Mathf.PI;
            float beat = 0.6f + 0.4f * Mathf.Sin(t * 5.5f);
            float sag = 0.8f + 0.2f * Mathf.Sin(t * 0.5f);
            float tone = Mathf.Sin(t * 55f) * 0.5f + Mathf.Sin(t * 110f + Mathf.Sin(t * 5.5f)) * 0.35f +
                         Mathf.Sin(t * 220.5f) * 0.15f;
            data[i] = tone * beat * sag * 0.8f;
        }

        AudioClip clip = AudioClip.Create("GeneratorStrain", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>The engine picking up or dropping its speed.</summary>
    private static AudioClip CreateRevClip(string name, float fromHz, float toHz)
    {
        const int rate = 22050;
        float[] data = new float[(int)(rate * 1.4f)];
        float phase = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)(data.Length - 1);
            phase += Mathf.Lerp(fromHz, toHz, Mathf.SmoothStep(0f, 1f, t * 1.6f)) / rate * 2f * Mathf.PI;

            float tone = Mathf.Sin(phase) * 0.5f + Mathf.Sin(phase * 2f + 0.4f) * 0.3f +
                         Mathf.Sin(phase * 3f) * 0.15f + Mathf.Sin(phase * 0.5f) * 0.2f;
            float envelope = Mathf.Clamp01(t * 10f) * Mathf.Clamp01((1f - t) * 2f);
            data[i] = Mathf.Clamp(tone * 1.4f, -0.9f, 0.9f) * envelope;
        }

        AudioClip clip = AudioClip.Create(name, data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void Log(string message)
    {
        if (enableDebugLogs)
            Debug.Log("[PowerLoad] " + message, this);
    }
}
