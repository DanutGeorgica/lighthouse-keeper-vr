using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;

/// <summary>
/// Fog weather: Clear, Mist and Fog Bank. The scene's fog as it is set up
/// (RenderSettings fog + the volumetric fog volume) is "Clear"; Mist and
/// Fog Bank thicken it by the multipliers below. Changes fade over a
/// transition of about 25 seconds.
///
/// The weather picks its next state at random when the current one has
/// lasted long enough. Fog banks get more likely as Intensity rises
/// (the ShiftManager sets it from shift progress). While paused (the
/// tutorial) it fades back to Clear and stays there.
///
/// The next state is decided a little ahead, so the air pressure (the
/// barometer on the control panel) starts to fall before the fog arrives.
/// </summary>
[DisallowMultipleComponent]
public class WeatherSystem : MonoBehaviour
{
    public enum WeatherState
    {
        Clear,
        Mist,
        FogBank
    }

    [Serializable]
    public class PressureEvent : UnityEvent<float> { }

    [Serializable]
    private class StateSettings
    {
        [Tooltip("Multiplier on the scene's fog density (RenderSettings).")]
        [Min(0f)] public float fogDensityMultiplier = 1f;

        [Tooltip("Multiplier on the volumetric fog density.")]
        [Min(0f)] public float volumetricDensityMultiplier = 1f;

        [Tooltip("Multiplier on the volumetric fog attenuation distance (lower = thicker).")]
        [Min(0.01f)] public float attenuationMultiplier = 1f;

        [Tooltip("0 = the scene's fog colour, 1 = Heavy Fog Colour. Darker " +
                 "fog blends the sea into the night sky.")]
        [Range(0f, 1f)] public float fogColorBlend;

        [Tooltip("0 = normal sky, 1 = stars and moon hidden behind the fog.")]
        [Range(0f, 1f)] public float skyDim;

        [Tooltip("How long the state lasts before the weather moves on (seconds, min/max).")]
        public Vector2 duration = new Vector2(60f, 120f);

        [Tooltip("Optional fog ambience volume in this state.")]
        [Range(0f, 1f)] public float ambienceVolume;
    }

    [Header("References")]
    [Tooltip("The global volume with the volumetric fog. Optional.")]
    [SerializeField] private Volume fogVolume;

    [Tooltip("Optional looping ambience (wind, distant surf) that swells in fog.")]
    [SerializeField] private AudioSource fogAmbience;

    [Header("States")]
    [SerializeField] private StateSettings clear = new StateSettings
    {
        fogDensityMultiplier = 1f,
        volumetricDensityMultiplier = 1f,
        attenuationMultiplier = 1f,
        fogColorBlend = 0f,
        skyDim = 0f,
        duration = new Vector2(60f, 120f),
        ambienceVolume = 0f
    };

    [SerializeField] private StateSettings mist = new StateSettings
    {
        fogDensityMultiplier = 1.5f,
        volumetricDensityMultiplier = 1.2f,
        attenuationMultiplier = 0.75f,
        fogColorBlend = 0.45f,
        skyDim = 0.45f,
        duration = new Vector2(40f, 80f),
        ambienceVolume = 0.25f
    };

    [SerializeField] private StateSettings fogBank = new StateSettings
    {
        fogDensityMultiplier = 2.4f,
        volumetricDensityMultiplier = 1.4f,
        attenuationMultiplier = 0.55f,
        fogColorBlend = 1f,
        skyDim = 1f,
        duration = new Vector2(45f, 75f),
        ambienceVolume = 0.6f
    };

    [Header("Heavy Fog Look")]
    [Tooltip("Fog colour at Fog Colour Blend 1.")]
    [SerializeField] private Color heavyFogColor = new Color(0.3f, 0.3f, 0.32f);

    [Tooltip("Skybox tint at Sky Dim 1.")]
    [SerializeField] private Color heavySkyTint = new Color(0.35f, 0.35f, 0.37f, 0.5f);

    [Tooltip("Skybox exposure multiplier at Sky Dim 1.")]
    [SerializeField, Range(0f, 1f)] private float heavySkyExposure = 0.45f;

    [Header("Timing")]
    [Tooltip("Seconds for the fog to fade from one state to the next.")]
    [SerializeField, Min(0.1f)] private float transitionDuration = 25f;

    [Tooltip("Chance that the next change is a fog bank, at Intensity 0 and 1.")]
    [SerializeField] private Vector2 fogBankChance = new Vector2(0.15f, 0.6f);

    [Header("Air Pressure (barometer, 0-1)")]
    [Tooltip("Seconds before a change that the pressure starts to move. " +
             "Keep it below the shortest state duration.")]
    [SerializeField, Min(0f)] private float forecastTime = 35f;

    [Tooltip("Seconds the pressure takes from one end of the scale to the other.")]
    [SerializeField, Min(0.1f)] private float pressureSweepTime = 40f;

    [SerializeField, Range(0f, 1f)] private float clearPressure = 0.8f;
    [SerializeField, Range(0f, 1f)] private float mistPressure = 0.4f;
    [SerializeField, Range(0f, 1f)] private float fogBankPressure = 0.1f;

    [Header("Events")]
    [Tooltip("The air pressure, 0-1, whenever it changes.")]
    public PressureEvent onPressureChanged = new PressureEvent();

    [Tooltip("A fog bank has rolled in (the fade is past halfway).")]
    public UnityEvent onFogBankStarted;

    [Tooltip("The fog bank is lifting (the weather has moved on).")]
    public UnityEvent onFogBankEnded;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private WeatherState currentState = WeatherState.Clear;
    [SerializeField] private float stateTimeLeft;
    [SerializeField, Range(0f, 1f)] private float transitionProgress = 1f;
    [SerializeField, Range(0f, 1f)] private float intensity;
    [SerializeField] private bool paused;
    [SerializeField] private bool fogBankActive;
    [SerializeField] private bool hasForecast;
    [SerializeField] private WeatherState forecast;
    [SerializeField, Range(0f, 1f)] private float pressure;

    // Baseline ("Clear") values, read from the scene at start.
    private float baseFogDensity;
    private float baseVolumetricDensity;
    private float baseAttenuation;
    private Color baseFogColor;
    private VolumetricFogVolumeComponent volumetricFog;

    // A play-session copy of the skybox, so the asset is never changed.
    private Material originalSkybox;
    private Material skyMaterial;
    private Color baseSkyTint;
    private float baseSkyExposure;

    // Values the current fade starts from and heads to.
    private float fromFog, fromVolumetric, fromAttenuation, fromAmbience, fromColor, fromSky;
    private float toFog, toVolumetric, toAttenuation, toAmbience, toColor, toSky;
    private float currentColor, currentSky;

    public WeatherState CurrentState => currentState;

    /// <summary>0 = fog, 1 = fine weather. Moves ahead of the weather itself.</summary>
    public float Pressure => pressure;

    /// <summary>True while a fog bank is in (from halfway through its fade in).</summary>
    public bool IsFogBankActive => fogBankActive;

    /// <summary>0 = start of a shift, 1 = end. Fog banks get more likely.</summary>
    public float Intensity
    {
        get => intensity;
        set => intensity = Mathf.Clamp01(value);
    }

    /// <summary>
    /// While paused the weather fades back to Clear and holds there.
    /// Unpausing lets it move on again after a normal Clear period.
    /// </summary>
    public bool WeatherPaused
    {
        get => paused;
        set
        {
            if (paused == value)
                return;

            paused = value;
            Log(paused ? "Weather paused (back to clear)." : "Weather resumed.");

            if (paused)
                SetState(WeatherState.Clear);
            else
                stateTimeLeft = RandomDuration(clear);
        }
    }

    public event Action<WeatherState> StateChanged;

    // =========================================================
    // UNITY CALLBACKS
    // =========================================================

    private void Awake()
    {
        baseFogDensity = RenderSettings.fogDensity;
        baseFogColor = RenderSettings.fogColor;

        originalSkybox = RenderSettings.skybox;

        if (originalSkybox != null &&
            originalSkybox.HasProperty("_Tint") &&
            originalSkybox.HasProperty("_Exposure"))
        {
            skyMaterial = new Material(originalSkybox) { name = originalSkybox.name + " (Weather)" };
            baseSkyTint = skyMaterial.GetColor("_Tint");
            baseSkyExposure = skyMaterial.GetFloat("_Exposure");
            RenderSettings.skybox = skyMaterial;
        }

        // volume.profile gives this play session its own copy, so the
        // profile asset itself is never changed.
        if (fogVolume != null && fogVolume.sharedProfile != null &&
            fogVolume.profile.TryGet(out VolumetricFogVolumeComponent fog))
        {
            volumetricFog = fog;
            baseVolumetricDensity = fog.density.value;
            baseAttenuation = fog.attenuationDistance.value;
            fog.density.overrideState = true;
            fog.attenuationDistance.overrideState = true;
        }

        currentState = WeatherState.Clear;
        stateTimeLeft = RandomDuration(clear);
        CaptureTargets(clear);
        SnapToTargets();
        pressure = clearPressure;
    }

    private void Start() => onPressureChanged?.Invoke(pressure);

    private void OnDestroy()
    {
        // RenderSettings belong to the scene: put the original fog back.
        RenderSettings.fogDensity = baseFogDensity;
        RenderSettings.fogColor = baseFogColor;

        if (skyMaterial != null)
        {
            RenderSettings.skybox = originalSkybox;
            Destroy(skyMaterial);
        }
    }

    private void Update()
    {
        UpdateTransition();
        UpdatePressure();

        if (paused)
            return;

        stateTimeLeft -= Time.deltaTime;

        if (!hasForecast && stateTimeLeft <= forecastTime)
        {
            forecast = PickNextState();
            hasForecast = true;
            Log($"Forecast: {forecast} in {Mathf.Max(0f, stateTimeLeft):F0}s.");
        }

        if (stateTimeLeft <= 0f && transitionProgress >= 1f)
            SetState(forecast);
    }

    // =========================================================
    // STATE CHANGES
    // =========================================================

    private WeatherState PickNextState()
    {
        float bankChance = Mathf.Lerp(fogBankChance.x, fogBankChance.y, intensity);

        switch (currentState)
        {
            case WeatherState.Clear:
                return UnityEngine.Random.value < bankChance
                    ? WeatherState.FogBank
                    : WeatherState.Mist;

            case WeatherState.Mist:
                return UnityEngine.Random.value < bankChance
                    ? WeatherState.FogBank
                    : WeatherState.Clear;

            default:
                // A fog bank always lifts through mist.
                return WeatherState.Mist;
        }
    }

    /// <summary>Moves to a state, fading over the transition time.</summary>
    public void SetState(WeatherState state)
    {
        hasForecast = false;

        if (state == currentState && transitionProgress >= 1f)
        {
            stateTimeLeft = RandomDuration(GetSettings(state));
            return;
        }

        WeatherState previous = currentState;
        currentState = state;
        stateTimeLeft = RandomDuration(GetSettings(state));

        // Start the fade from wherever the fog is right now.
        fromFog = RenderSettings.fogDensity;
        fromVolumetric = volumetricFog != null ? volumetricFog.density.value : 0f;
        fromAttenuation = volumetricFog != null ? volumetricFog.attenuationDistance.value : 0f;
        fromAmbience = fogAmbience != null ? fogAmbience.volume : 0f;
        fromColor = currentColor;
        fromSky = currentSky;
        CaptureTargets(GetSettings(state));
        transitionProgress = 0f;

        if (previous == WeatherState.FogBank && state != WeatherState.FogBank)
            SetFogBankActive(false);

        Log($"Weather: {previous} -> {state} (lasts {stateTimeLeft:F0}s).");
        StateChanged?.Invoke(state);
    }

    /// <summary>Immediately clear, no fade (a fresh shift).</summary>
    public void ResetToClear()
    {
        currentState = WeatherState.Clear;
        stateTimeLeft = RandomDuration(clear);
        hasForecast = false;
        SetFogBankActive(false);
        CaptureTargets(clear);
        SnapToTargets();
        SetPressure(clearPressure);
        StateChanged?.Invoke(currentState);
    }

    [ContextMenu("Debug: Fog Bank Now")]
    private void DebugFogBank() => SetState(WeatherState.FogBank);

    [ContextMenu("Debug: Mist Now")]
    private void DebugMist() => SetState(WeatherState.Mist);

    [ContextMenu("Debug: Clear Now")]
    private void DebugClear() => SetState(WeatherState.Clear);

    // =========================================================
    // AIR PRESSURE
    // =========================================================

    private void UpdatePressure()
    {
        float target = GetPressure(hasForecast ? forecast : currentState);
        SetPressure(Mathf.MoveTowards(pressure, target, Time.deltaTime / pressureSweepTime));
    }

    private void SetPressure(float value)
    {
        if (Mathf.Approximately(pressure, value))
            return;

        pressure = value;
        onPressureChanged?.Invoke(pressure);
    }

    private float GetPressure(WeatherState state)
    {
        switch (state)
        {
            case WeatherState.Mist: return mistPressure;
            case WeatherState.FogBank: return fogBankPressure;
            default: return clearPressure;
        }
    }

    // =========================================================
    // FADING
    // =========================================================

    private void UpdateTransition()
    {
        if (transitionProgress >= 1f)
            return;

        transitionProgress = Mathf.Min(1f, transitionProgress + Time.deltaTime / transitionDuration);
        float t = Mathf.SmoothStep(0f, 1f, transitionProgress);

        RenderSettings.fogDensity = Mathf.Lerp(fromFog, toFog, t);

        if (volumetricFog != null)
        {
            volumetricFog.density.value = Mathf.Lerp(fromVolumetric, toVolumetric, t);
            volumetricFog.attenuationDistance.value = Mathf.Lerp(fromAttenuation, toAttenuation, t);
        }

        if (fogAmbience != null)
            fogAmbience.volume = Mathf.Lerp(fromAmbience, toAmbience, t);

        ApplyLook(Mathf.Lerp(fromColor, toColor, t), Mathf.Lerp(fromSky, toSky, t));

        if (currentState == WeatherState.FogBank && !fogBankActive && transitionProgress >= 0.5f)
            SetFogBankActive(true);
    }

    private void CaptureTargets(StateSettings settings)
    {
        toFog = baseFogDensity * settings.fogDensityMultiplier;
        toVolumetric = Mathf.Clamp01(baseVolumetricDensity * settings.volumetricDensityMultiplier);
        toAttenuation = Mathf.Max(0.05f, baseAttenuation * settings.attenuationMultiplier);
        toAmbience = settings.ambienceVolume;
        toColor = settings.fogColorBlend;
        toSky = settings.skyDim;
    }

    private void ApplyLook(float colorBlend, float skyDim)
    {
        currentColor = colorBlend;
        currentSky = skyDim;

        RenderSettings.fogColor = Color.Lerp(baseFogColor, heavyFogColor, colorBlend);

        if (skyMaterial != null)
        {
            skyMaterial.SetColor("_Tint", Color.Lerp(baseSkyTint, heavySkyTint, skyDim * 0.85f));
            skyMaterial.SetFloat("_Exposure", baseSkyExposure * Mathf.Lerp(1f, heavySkyExposure, skyDim));
        }
    }

    private void SnapToTargets()
    {
        transitionProgress = 1f;
        RenderSettings.fogDensity = toFog;
        ApplyLook(toColor, toSky);

        if (volumetricFog != null)
        {
            volumetricFog.density.value = toVolumetric;
            volumetricFog.attenuationDistance.value = toAttenuation;
        }

        if (fogAmbience != null)
        {
            fogAmbience.volume = toAmbience;

            if (!fogAmbience.isPlaying && fogAmbience.clip != null)
                fogAmbience.Play();
        }
    }

    private void SetFogBankActive(bool active)
    {
        if (fogBankActive == active)
            return;

        fogBankActive = active;
        Log(active ? "Fog bank has rolled in." : "Fog bank is lifting.");

        if (active)
            onFogBankStarted?.Invoke();
        else
            onFogBankEnded?.Invoke();
    }

    private StateSettings GetSettings(WeatherState state)
    {
        switch (state)
        {
            case WeatherState.Mist: return mist;
            case WeatherState.FogBank: return fogBank;
            default: return clear;
        }
    }

    private static float RandomDuration(StateSettings settings)
    {
        float min = Mathf.Max(1f, settings.duration.x);
        float max = Mathf.Max(min, settings.duration.y);
        return UnityEngine.Random.Range(min, max);
    }

    private void Log(string message)
    {
        if (enableDebugLogs)
            Debug.Log("[Weather] " + message, this);
    }
}
