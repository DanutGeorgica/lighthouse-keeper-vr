
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Circuits protected by a fuse in the power box.
/// </summary>
public enum PowerCircuit
{
    InteriorLights = 0,
    Radio = 1,
    Radar = 2,
    Foghorn = 3
}

[DisallowMultipleComponent]
public class LighthouseGameManager : MonoBehaviour
{
    public static LighthouseGameManager Instance { get; private set; }

    private const string BeaconUnavailableBlockerId =
        "BeaconUnavailable";

    // =========================================================
    // BEACON
    // =========================================================

    [Header("Beacon")]
    [SerializeField] private LighthouseBeacon lighthouseBeacon;
    [SerializeField] private bool beaconStartsOn = false;
    [SerializeField] private int beaconOnPosition = 1;

    [Header("Beacon Speed Knob")]
    [SerializeField, Range(0, 6)]
    private int beaconSpeedStartsAt = 3;

    [Header("Beacon Runtime Information")]
    [SerializeField] private bool isBeaconPowered;

    // =========================================================
    // BEACON NAVIGATION CLEARANCE
    // =========================================================

    [Header("Beacon Navigation Clearance")]

    [Tooltip("Frequency required to send the fleet-wide beacon clearance.")]
    [SerializeField, Range(0, 6)]
    private int beaconClearanceRequiredFrequency = 4;

    [Tooltip("Transmission generated when the beacon becomes unavailable.")]
    [SerializeField, TextArea(3, 5)]
    private string beaconUnavailableMessage =
        "This is a vessel near the lighthouse. Your beacon appears to be offline. Please restore illumination so we can continue safely.";

    [Tooltip("The player's only response to the beacon restoration request.")]
    [SerializeField, TextArea(1, 3)]
    private string beaconClearanceResponse =
        "Beacon restored. You may continue.";

    [Header("Beacon Clearance Runtime Information")]
    [SerializeField] private bool isBeaconClearanceGranted;

    [SerializeField] private bool isBeaconClearanceRequestOutstanding;

    private bool beaconNavigationInitialized;

    public bool IsBeaconClearanceGranted =>
        isBeaconClearanceGranted;

    // =========================================================
    // FOGHORN
    // =========================================================

    [Header("Foghorn")]
    [SerializeField] private FoghornController foghornController;

    // =========================================================
    // FAULT SCHEDULING
    // =========================================================

    [Header("Fault Scheduling")]

    [Tooltip(
        "Central configuration for all automatically or manually " +
        "triggered lighthouse faults."
    )]
    [SerializeField]
    private LighthouseFaultDefinition[] faultDefinitions =
        Array.Empty<LighthouseFaultDefinition>();

    [Header("Fault Runtime Information")]
    [SerializeField] private int activeFaultCount;

    [Tooltip("While true, faults never fire on their own (the tutorial triggers them instead).")]
    [SerializeField] private bool automaticFaultsPaused;

    [Tooltip(
        "Scales every fault's random interval (set by the ShiftManager " +
        "for the difficulty curve). 1 = the intervals as configured."
    )]
    [SerializeField, Min(0.01f)] private float faultIntervalMultiplier = 1f;

    public float FaultIntervalMultiplier
    {
        get => faultIntervalMultiplier;
        set => faultIntervalMultiplier = Mathf.Max(0.01f, value);
    }

    /// <summary>
    /// Pauses the automatic fault timers. Faults can still be triggered
    /// manually with TriggerFault. When unpaused, every fault gets a fresh
    /// random timer counting from that moment.
    /// </summary>
    public bool AutomaticFaultsPaused
    {
        get => automaticFaultsPaused;
        set
        {
            if (automaticFaultsPaused == value)
                return;

            automaticFaultsPaused = value;

            if (!value && faultDefinitions != null)
            {
                foreach (LighthouseFaultDefinition definition in faultDefinitions)
                {
                    if (definition != null && !definition.IsActive)
                        ScheduleNextFault(definition);
                }
            }

            Log($"Automatic faults {(value ? "PAUSED" : "RESUMED")}.");
        }
    }

    // =========================================================
    // FRESNEL MAINTENANCE
    // =========================================================

    [Header("Fresnel Maintenance")]
    [SerializeField] private FresnelDirtSpawner fresnelDirtSpawner;

    [Header("Fresnel Maintenance Runtime Information")]
    [SerializeField] private bool isFresnelCleaningRequired;

    [SerializeField] private float timeUntilNextFresnelMaintenance;

    // =========================================================
    // GENERATOR
    // =========================================================

    [Header("Generator")]
    [SerializeField] private GeneratorController generatorController;

    [Header("Fuel Consumption (Litres per Minute)")]

    [Tooltip(
        "Fuel consumed by the running generator itself, " +
        "even when no powered equipment is active."
    )]
    [SerializeField, Min(0f)]
    private float generatorIdleFuelConsumptionPerMinute = 0.1f;

    [Tooltip(
        "Additional fuel consumed while the Fresnel lens " +
        "is switched ON and powered."
    )]
    [SerializeField, Min(0f)]
    private float beaconFuelConsumptionPerMinute = 0.3f;

    [Tooltip(
        "Additional fuel consumed while the interior lights " +
        "are switched ON and powered."
    )]
    [SerializeField, Min(0f)]
    private float interiorLightsFuelConsumptionPerMinute = 0.1f;

    [Tooltip(
        "Additional fuel consumed while the radar " +
        "is switched ON and powered."
    )]
    [SerializeField, Min(0f)]
    private float radarFuelConsumptionPerMinute = 0.1f;

    [Tooltip(
        "The generator is considered low on fuel below this percentage."
    )]
    [SerializeField, Range(0f, 1f)]
    private float generatorLowFuelThreshold = 0.25f;

    [Header("Generator Runtime Information")]
    [SerializeField]
    private GeneratorController.GeneratorState currentGeneratorState;

    [SerializeField]
    private float currentGeneratorFuel;

    [SerializeField]
    private float currentGeneratorFuelPercentage;

    [SerializeField]
    private bool isGeneratorLowOnFuel;

    [SerializeField]
    private float currentGeneratorFuelConsumptionPerMinute;

    // =========================================================
    // INTERIOR LIGHTS
    // =========================================================

    [Header("Interior Lights")]
    [SerializeField] private Light[] interiorLights;

    [Header("Interior Lights Runtime Information")]
    [SerializeField] private bool areInteriorLightsPowered;

    // =========================================================
    // RADAR
    // =========================================================

    [Header("Radar")]
    [SerializeField] private RadarDisplay radarDisplay;

    [Tooltip("Must match the starting position of the radar's power lever.")]
    [SerializeField] private bool radarStartsOn = false;

    [Header("Radar Runtime Information")]
    [SerializeField] private bool isRadarPowered;

    // =========================================================
    // FUSES
    // =========================================================

    [Header("Fuse Runtime Information")]
    [Tooltip("Indexed by PowerCircuit. Reported by the FuseBox.")]
    [SerializeField]
    private bool[] circuitFuseOk = { true, true, true, true };

    // =========================================================
    // RADIO POWER
    // =========================================================

    [Header("Radio Power")]
    [SerializeField] private bool radioStartsOn = false;

    [Tooltip("The indicator light on the physical radio power switch.")]
    [SerializeField] private Light radioPowerIndicatorLight;

    // =========================================================
    // RADIO FREQUENCY
    // =========================================================

    [Header("Radio Frequency")]
    [SerializeField, Range(0, 6)]
    private int radioFrequencyStartsAt = 3;

    [Tooltip(
        "Percentage chance of corrupting each character " +
        "per frequency step of error."
    )]
    [SerializeField, Range(0f, 0.25f)]
    private float corruptionChancePerFrequencyStep = 0.10f;

    // =========================================================
    // RADIO UI
    // =========================================================

    [Header("Radio UI")]
    [SerializeField] private GameObject radioMessagePanel;

    [SerializeField] private TMP_Text radioMessageText;

    [SerializeField] private TMP_Text radioFrequencyText;

    [SerializeField] private TMP_Text[] radioResponseOptionTexts;

    [Header("Radio UI Colors")]
    [SerializeField] private Color normalResponseColor = Color.white;

    [SerializeField] private Color selectedResponseColor = Color.yellow;

    // =========================================================
    // BOAT RADIO INTEGRATION
    // =========================================================

    [Header("Boat Radio Integration")]
    [SerializeField] private BoatSpawner boatSpawner;

    // =========================================================
    // DEBUG
    // =========================================================

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    [SerializeField] private bool queueMockRadioMessagesOnStart = true;

    // =========================================================
    // GAMEPLAY STATES
    // =========================================================

    public bool IsBeaconOn { get; private set; }

    public bool IsBeaconPowered => isBeaconPowered;

    public int CurrentBeaconSpeedStep { get; private set; } = 3;

    public bool AreInteriorLightsOn { get; private set; }

    public bool AreInteriorLightsPowered => areInteriorLightsPowered;

    public bool IsRadarOn { get; private set; }

    public bool IsRadarPowered => isRadarPowered;

    public bool IsFresnelCleaningRequired =>
        isFresnelCleaningRequired;

    public float TimeUntilNextFresnelMaintenance =>
        timeUntilNextFresnelMaintenance;

    public GeneratorController.GeneratorState CurrentGeneratorState =>
        currentGeneratorState;

    public bool IsGeneratorRunning =>
        currentGeneratorState ==
        GeneratorController.GeneratorState.Running;

    public float CurrentGeneratorFuel => currentGeneratorFuel;

    public float GeneratorFuelCapacity { get; private set; }

    public float GeneratorFuelPercentage =>
        currentGeneratorFuelPercentage;

    public bool IsGeneratorLowOnFuel => isGeneratorLowOnFuel;

    public float GeneratorFuelConsumptionPerMinute =>
        currentGeneratorFuelConsumptionPerMinute;

    public bool IsRadioOn { get; private set; }

    /// <summary>Radio switch on and its fuse intact.</summary>
    public bool IsRadioPowered =>
        IsRadioOn && IsCircuitFuseOk(PowerCircuit.Radio);

    public int CurrentRadioFrequency { get; private set; } = 3;

    public string CurrentRadioMessage { get; private set; }

    public int RequiredRadioFrequency { get; private set; }

    public bool IsRadioFrequencyCorrect =>
        CurrentRadioMessage != null &&
        CurrentRadioFrequency == RequiredRadioFrequency;

    public int QueuedRadioMessageCount =>
        pendingRadioMessages.Count;

    public string[] CurrentRadioResponseOptions { get; private set; }
        = Array.Empty<string>();

    public int SelectedRadioResponseIndex { get; private set; } = -1;

    public string SelectedRadioResponse =>
        SelectedRadioResponseIndex >= 0 &&
        SelectedRadioResponseIndex < CurrentRadioResponseOptions.Length
            ? CurrentRadioResponseOptions[SelectedRadioResponseIndex]
            : null;

    public GameObject CurrentRadioTargetBoat =>
        currentRadioMessageData != null
            ? currentRadioMessageData.TargetBoat
            : null;

    private bool radioResponseAlreadySubmitted;

    private bool startupInitializationCompleted;

    private string displayedRadioMessage = "";

    private string[] displayedRadioResponseOptions =
        Array.Empty<string>();

    // =========================================================
    // RADIO MESSAGE DATA
    // =========================================================

    private class RadioMessageData
    {
        public string Message;

        public int RequiredFrequency;

        public string[] ResponseOptions;

        public GameObject TargetBoat;

        public BoatRadioResponseOption[] BoatResponseActions;

        public bool IsBeaconClearanceRequest;

        public bool IsBoatMessage =>
            BoatResponseActions != null;

        public RadioMessageData(
            string message,
            int requiredFrequency,
            string[] responseOptions,
            GameObject targetBoat = null,
            BoatRadioResponseOption[] boatResponseActions = null,
            bool isBeaconClearanceRequest = false)
        {
            Message = message;

            RequiredFrequency = requiredFrequency;

            ResponseOptions =
                (string[])responseOptions.Clone();

            TargetBoat = targetBoat;

            BoatResponseActions = boatResponseActions != null
                ? (BoatRadioResponseOption[])boatResponseActions.Clone()
                : null;

            IsBeaconClearanceRequest = isBeaconClearanceRequest;
        }
    }

    private readonly Queue<RadioMessageData> pendingRadioMessages =
        new Queue<RadioMessageData>();

    private RadioMessageData currentRadioMessageData;

    // =========================================================
    // EVENTS
    // =========================================================

    // Requested switch/lever states.

    public event Action<bool> BeaconPowerChanged;

    public event Action<int> BeaconSpeedChanged;

    public event Action<bool> InteriorLightsChanged;

    // Actual equipment power.

    public event Action<bool> BeaconPoweredChanged;

    public event Action<bool> InteriorLightsPoweredChanged;

    public event Action<PowerCircuit, bool> CircuitFuseChanged;

    public event Action<bool> RadarChanged;

    public event Action<bool> RadarPoweredChanged;

    public event Action FoghornTriggered;

    // Fresnel maintenance.

    public event Action FresnelCleaningRequired;

    public event Action FresnelCleaningCompleted;

    // Generator.

    public event Action<GeneratorController.GeneratorState>
        GeneratorStateChanged;

    public event Action<float, float> GeneratorFuelChanged;

    public event Action<bool> GeneratorLowFuelChanged;

    // Faults.

    public event Action<string> FaultActivated;

    public event Action<string> FaultResolved;

    // Radio.

    public event Action<bool> RadioPowerChanged;

    public event Action<int> RadioFrequencyChanged;

    public event Action<string, string[]> RadioMessageReceived;

    public event Action<int> RadioResponseSelectionChanged;

    public event Action<string> RadioResponseSubmitted;

    public event Action<GameObject, BoatRadioResponseOption>
        BoatRadioResponseApplied;

    public event Action BeaconNavigationClearanceGranted;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError(
                "[GameManager] Another LighthouseGameManager already exists!",
                this
            );

            enabled = false;
            return;
        }

        Instance = this;
    }

    private void OnEnable()
    {
        if (boatSpawner != null)
        {
            boatSpawner.BoatWaitingForInstruction +=
                HandleBoatWaitingForInstruction;

            boatSpawner.BoatRemoved +=
                HandleBoatRemoved;
        }
    }

    private void OnDisable()
    {
        if (boatSpawner != null)
        {
            boatSpawner.BoatWaitingForInstruction -=
                HandleBoatWaitingForInstruction;

            boatSpawner.BoatRemoved -=
                HandleBoatRemoved;
        }
    }

    private void Start()
    {
        InitializeGeneratorTracking();

        // Initialize fault definitions and their automatic schedules.
        InitializeFaultSystem();

        // Beacon startup configuration.
        ApplyBeaconSpeedStep(beaconSpeedStartsAt, false);

        ApplyBeaconState(beaconStartsOn, false);

        // Interior lights start ON as a requested switch state.
        ApplyInteriorLights(true, false);

        ApplyRadarState(radarStartsOn, false);

        RecalculateGeneratorFuelConsumption();

        // Radio startup configuration.
        ApplyRadioFrequency(radioFrequencyStartsAt, false);

        ApplyRadioPower(radioStartsOn, false);

        UpdateRadioUI();

        // The initial beacon state is now established.
        // If it is unavailable at startup, the fleet starts blocked.
        startupInitializationCompleted = true;

        InitializeBeaconNavigationState();

        if (queueMockRadioMessagesOnStart)
        {
            QueueMockRadioMessages();
        }
    }

    private void Update()
    {
        UpdateGeneratorFuelConsumption();

        UpdateFaultScheduling();
    }

    private void OnDestroy()
    {
        if (generatorController != null)
        {
            generatorController.StateChanged -=
                HandleGeneratorStateChanged;

            generatorController.FuelChanged -=
                HandleGeneratorFuelChanged;
        }

        if (fresnelDirtSpawner != null)
        {
            fresnelDirtSpawner.DirtSpotCleaned -=
                HandleFresnelDirtSpotCleaned;
        }

        if (Instance == this)
            Instance = null;
    }

    // =========================================================
    // FAULT SYSTEM INITIALIZATION
    // =========================================================

    private void InitializeFaultSystem()
    {
        if (fresnelDirtSpawner != null)
        {
            fresnelDirtSpawner.DirtSpotCleaned +=
                HandleFresnelDirtSpotCleaned;
        }

        if (faultDefinitions == null)
            faultDefinitions = Array.Empty<LighthouseFaultDefinition>();

        HashSet<string> registeredIds =
            new HashSet<string>(StringComparer.Ordinal);

        foreach (LighthouseFaultDefinition definition in faultDefinitions)
        {
            if (definition == null)
                continue;

            if (string.IsNullOrWhiteSpace(definition.FaultId))
            {
                Debug.LogError(
                    "[GameManager] A fault definition has an empty Fault ID!",
                    this
                );

                continue;
            }

            if (!registeredIds.Add(definition.FaultId))
            {
                Debug.LogError(
                    $"[GameManager] Duplicate Fault ID: " +
                    $"'{definition.FaultId}'. Fault IDs must be unique.",
                    this
                );

                continue;
            }

            definition.SetActive(false);

            if (definition.StartsActive)
            {
                TriggerFault(definition.FaultId);
            }
            else
            {
                ScheduleNextFault(definition);
            }
        }

        UpdateFaultRuntimeInformation();
    }

    // =========================================================
    // FAULT SCHEDULING
    // =========================================================

    private void UpdateFaultScheduling()
    {
        if (faultDefinitions == null)
            return;

        if (automaticFaultsPaused)
        {
            UpdateFaultRuntimeInformation();
            return;
        }

        foreach (LighthouseFaultDefinition definition in faultDefinitions)
        {
            if (definition == null ||
                !definition.IsEnabled ||
                !definition.SpawnAutomatically ||
                definition.IsActive)
            {
                continue;
            }

            if (Time.time < definition.NextSpawnTime)
                continue;

            TriggerFault(definition.FaultId);
        }

        UpdateFaultRuntimeInformation();
    }

    private void ScheduleNextFault(
        LighthouseFaultDefinition definition)
    {
        if (definition == null ||
            !definition.IsEnabled ||
            !definition.SpawnAutomatically)
        {
            return;
        }

        float interval = UnityEngine.Random.Range(
            definition.MinimumInterval,
            definition.MaximumInterval
        ) * Mathf.Max(0.01f, faultIntervalMultiplier);

        definition.NextSpawnTime = Time.time + interval;

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[GameManager] Fault '{definition.FaultId}' " +
                $"scheduled in {interval:F0} seconds.",
                this
            );
        }
    }

    // =========================================================
    // FAULT ACTIVATION
    // =========================================================

    /// <summary>
    /// Attempts to activate a configured fault by its ID.
    /// Returns false if the fault is missing, disabled or already active.
    /// </summary>
    public bool TriggerFault(string faultId)
    {
        LighthouseFaultDefinition definition =
            FindFaultDefinition(faultId);

        if (definition == null)
        {
            Debug.LogWarning(
                $"[GameManager] Cannot trigger fault '{faultId}': " +
                "no matching fault definition exists.",
                this
            );

            return false;
        }

        if (!definition.IsEnabled)
        {
            Log(
                $"Fault '{faultId}' is disabled in its configuration."
            );

            return false;
        }

        if (definition.IsActive)
        {
            Log(
                $"Fault '{faultId}' is already active."
            );

            return false;
        }

        bool wasFresnelRequired = isFresnelCleaningRequired;

        // Built-in Fresnel spawning.
        if (definition.SpawnMode ==
            LighthouseFaultSpawnMode.FresnelDirtSpot)
        {
            if (fresnelDirtSpawner == null)
            {
                LogWarning(
                    $"Cannot spawn '{faultId}': FresnelDirtSpawner is missing."
                );

                ScheduleNextFault(definition);
                return false;
            }

            bool spawned =
                fresnelDirtSpawner.SpawnRandomDirtSpot();

            if (!spawned)
            {
                LogWarning(
                    $"Could not spawn fault '{faultId}': " +
                    "no available dirt spot was found."
                );

                ScheduleNextFault(definition);
                return false;
            }
        }

        // Register the fault before invoking its callback.
        // This allows callback scripts to resolve it if necessary.
        definition.SetActive(true);

        // Optional configured activation action.
        definition.InvokeActivated();

        if (definition.AffectsBeacon)
        {
            ApplyBeaconOutputPower();
        }

        UpdateFaultRuntimeInformation();

        if (!wasFresnelRequired && isFresnelCleaningRequired)
        {
            FresnelCleaningRequired?.Invoke();
        }

        FaultActivated?.Invoke(faultId);

        Log($"Fault activated: '{faultId}'.");

        return true;
    }

    // =========================================================
    // FAULT RESOLUTION
    // =========================================================

    /// <summary>
    /// Resolves an active fault and schedules its next occurrence
    /// if automatic spawning is enabled.
    /// </summary>
    public bool ResolveFault(string faultId)
    {
        LighthouseFaultDefinition definition =
            FindFaultDefinition(faultId);

        if (definition == null)
        {
            Debug.LogWarning(
                $"[GameManager] Cannot resolve fault '{faultId}': " +
                "no matching fault definition exists.",
                this
            );

            return false;
        }

        if (!definition.IsActive)
        {
            LogWarning(
                $"Cannot resolve fault '{faultId}': it is not active."
            );

            return false;
        }

        bool wasFresnelRequired = isFresnelCleaningRequired;

        definition.SetActive(false);

        definition.InvokeResolved();

        if (definition.AffectsBeacon)
        {
            ApplyBeaconOutputPower();
        }

        ScheduleNextFault(definition);

        UpdateFaultRuntimeInformation();

        if (wasFresnelRequired && !isFresnelCleaningRequired)
        {
            FresnelCleaningCompleted?.Invoke();
        }

        FaultResolved?.Invoke(faultId);

        Log($"Fault resolved: '{faultId}'.");

        return true;
    }

    /// <summary>
    /// Convenience method for externally controlled beacon faults.
    /// The requested fault must exist and have Affects Beacon enabled.
    /// </summary>
    public bool SetBeaconFault(string faultId, bool faulted)
    {
        LighthouseFaultDefinition definition =
            FindFaultDefinition(faultId);

        if (definition == null)
        {
            Debug.LogWarning(
                $"[GameManager] Beacon fault '{faultId}' is not configured.",
                this
            );

            return false;
        }

        if (!definition.AffectsBeacon)
        {
            Debug.LogWarning(
                $"[GameManager] Fault '{faultId}' is not configured " +
                "to affect beacon operation.",
                this
            );

            return false;
        }

        return faulted
            ? TriggerFault(faultId)
            : ResolveFault(faultId);
    }

    public bool IsFaultActive(string faultId)
    {
        LighthouseFaultDefinition definition =
            FindFaultDefinition(faultId);

        return definition != null && definition.IsActive;
    }

    private LighthouseFaultDefinition FindFaultDefinition(string faultId)
    {
        if (string.IsNullOrWhiteSpace(faultId) ||
            faultDefinitions == null)
        {
            return null;
        }

        foreach (LighthouseFaultDefinition definition in faultDefinitions)
        {
            if (definition == null)
                continue;

            if (string.Equals(
                definition.FaultId,
                faultId,
                StringComparison.Ordinal))
            {
                return definition;
            }
        }

        return null;
    }

    private bool HasActiveBeaconFaults()
    {
        if (faultDefinitions == null)
            return false;

        foreach (LighthouseFaultDefinition definition in faultDefinitions)
        {
            if (definition != null &&
                definition.IsActive &&
                definition.AffectsBeacon)
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateFaultRuntimeInformation()
    {
        activeFaultCount = 0;

        bool fresnelRequired = false;

        float nextFresnelTime = float.PositiveInfinity;

        if (faultDefinitions != null)
        {
            foreach (LighthouseFaultDefinition definition in faultDefinitions)
            {
                if (definition == null)
                    continue;

                if (definition.IsActive)
                    activeFaultCount++;

                if (definition.SpawnMode !=
                    LighthouseFaultSpawnMode.FresnelDirtSpot)
                {
                    continue;
                }

                if (definition.IsActive)
                {
                    fresnelRequired = true;
                }
                else if (definition.IsEnabled &&
                         definition.SpawnAutomatically)
                {
                    nextFresnelTime = Mathf.Min(
                        nextFresnelTime,
                        definition.NextSpawnTime
                    );
                }
            }
        }

        isFresnelCleaningRequired = fresnelRequired;

        timeUntilNextFresnelMaintenance =
            !fresnelRequired && !float.IsPositiveInfinity(nextFresnelTime)
                ? Mathf.Max(0f, nextFresnelTime - Time.time)
                : 0f;
    }

    // =========================================================
    // FRESNEL MAINTENANCE EVENT
    // =========================================================

    private void HandleFresnelDirtSpotCleaned(
        FresnelDirtSpot cleanedSpot)
    {
        // The overall maintenance task is complete only when no
        // active dirt spots remain.

        if (fresnelDirtSpawner != null &&
            fresnelDirtSpawner.HasActiveDirtSpots)
        {
            return;
        }

        if (!isFresnelCleaningRequired)
            return;

        // Resolve every active fault using the built-in Fresnel
        // dirt-spawning mode.
        List<string> activeFresnelFaults = new List<string>();

        if (faultDefinitions != null)
        {
            foreach (LighthouseFaultDefinition definition in faultDefinitions)
            {
                if (definition == null ||
                    !definition.IsActive ||
                    definition.SpawnMode !=
                        LighthouseFaultSpawnMode.FresnelDirtSpot)
                {
                    continue;
                }

                activeFresnelFaults.Add(definition.FaultId);
            }
        }

        foreach (string faultId in activeFresnelFaults)
        {
            ResolveFault(faultId);
        }

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[GameManager] Fresnel maintenance cleaning completed. " +
                $"Last cleaned spot: " +
                $"{(cleanedSpot != null ? cleanedSpot.name : "unknown")}.",
                this
            );
        }
    }

    // =========================================================
    // GENERATOR INITIALIZATION
    // =========================================================

    private void InitializeGeneratorTracking()
    {
        if (generatorController == null)
        {
            Debug.LogWarning(
                "[GameManager] GeneratorController reference is missing! " +
                "Generator tracking and fuel consumption are disabled.",
                this
            );

            return;
        }

        generatorController.StateChanged +=
            HandleGeneratorStateChanged;

        generatorController.FuelChanged +=
            HandleGeneratorFuelChanged;

        currentGeneratorState =
            generatorController.CurrentState;

        currentGeneratorFuel =
            generatorController.CurrentFuel;

        GeneratorFuelCapacity =
            generatorController.FuelCapacity;

        currentGeneratorFuelPercentage =
            GeneratorFuelCapacity > 0f
                ? Mathf.Clamp01(
                    currentGeneratorFuel / GeneratorFuelCapacity
                )
                : 0f;

        isGeneratorLowOnFuel =
            currentGeneratorFuelPercentage < generatorLowFuelThreshold;

        if (enableDebugLogs)
        {
            Debug.Log(
                $"[GameManager] Generator tracking initialized. " +
                $"State: {currentGeneratorState}. " +
                $"Fuel: {currentGeneratorFuel:F1}/" +
                $"{GeneratorFuelCapacity:F1} L. " +
                $"Low fuel: {isGeneratorLowOnFuel}.",
                this
            );
        }
    }

    // =========================================================
    // GENERATOR EVENT HANDLERS
    // =========================================================

    private void HandleGeneratorStateChanged(
        GeneratorController.GeneratorState newState)
    {
        currentGeneratorState = newState;

        ApplyGeneratorPowerToConsumers();

        RecalculateGeneratorFuelConsumption();

        GeneratorStateChanged?.Invoke(newState);

        Log($"Generator state updated: {newState}.");
    }

    private void HandleGeneratorFuelChanged(
        float currentFuel,
        float fuelCapacity)
    {
        bool wasLowOnFuel = isGeneratorLowOnFuel;

        currentGeneratorFuel = currentFuel;

        GeneratorFuelCapacity = fuelCapacity;

        currentGeneratorFuelPercentage =
            fuelCapacity > 0f
                ? Mathf.Clamp01(currentFuel / fuelCapacity)
                : 0f;

        isGeneratorLowOnFuel =
            currentGeneratorFuelPercentage < generatorLowFuelThreshold;

        GeneratorFuelChanged?.Invoke(
            currentFuel,
            fuelCapacity
        );

        if (wasLowOnFuel != isGeneratorLowOnFuel)
        {
            GeneratorLowFuelChanged?.Invoke(isGeneratorLowOnFuel);

            Log(
                $"Generator low-fuel status changed to " +
                $"{isGeneratorLowOnFuel}. " +
                $"Fuel: {currentGeneratorFuelPercentage * 100f:F1}%."
            );
        }
    }

    // =========================================================
    // GENERATOR FUEL CONSUMPTION
    // =========================================================

    private void UpdateGeneratorFuelConsumption()
    {
        if (generatorController == null ||
            !generatorController.IsRunning ||
            currentGeneratorFuelConsumptionPerMinute <= 0f)
        {
            return;
        }

        float fuelToConsume =
            currentGeneratorFuelConsumptionPerMinute / 60f *
            Time.deltaTime;

        generatorController.ConsumeFuel(fuelToConsume);
    }

    private void RecalculateGeneratorFuelConsumption()
    {
        float totalConsumption = 0f;

        if (IsGeneratorRunning)
        {
            totalConsumption += generatorIdleFuelConsumptionPerMinute;

            if (isBeaconPowered)
                totalConsumption += beaconFuelConsumptionPerMinute;

            if (areInteriorLightsPowered)
                totalConsumption += interiorLightsFuelConsumptionPerMinute;

            if (isRadarPowered)
                totalConsumption += radarFuelConsumptionPerMinute;
        }

        bool consumptionChanged = !Mathf.Approximately(
            currentGeneratorFuelConsumptionPerMinute,
            totalConsumption
        );

        currentGeneratorFuelConsumptionPerMinute = totalConsumption;

        if (consumptionChanged && enableDebugLogs)
        {
            Debug.Log(
                $"[GameManager] Total generator fuel consumption: " +
                $"{currentGeneratorFuelConsumptionPerMinute:F3} L/min.",
                this
            );
        }
    }

    // =========================================================
    // BEACON POWER
    // =========================================================

    public void HandleBeaconKeyPosition(int position)
    {
        SetBeaconPower(position == beaconOnPosition);
    }

    public void SetBeaconPower(bool powered)
    {
        ApplyBeaconState(powered, true);
    }

    public void ToggleBeacon()
    {
        SetBeaconPower(!IsBeaconOn);
    }

    private void ApplyBeaconState(bool powered, bool notify)
    {
        bool stateChanged = IsBeaconOn != powered;

        // Remember the physical switch position, even during outages.

        IsBeaconOn = powered;

        ApplyBeaconOutputPower();

        RecalculateGeneratorFuelConsumption();

        if (notify && stateChanged)
            BeaconPowerChanged?.Invoke(powered);

        Log(
            $"Beacon switch is now {(powered ? "ON" : "OFF")}. " +
            $"Actual power: {(isBeaconPowered ? "ON" : "OFF")}."
        );
    }

    private void ApplyBeaconOutputPower()
    {
        bool wasPowered = isBeaconPowered;

        bool shouldBePowered =
            IsBeaconOn &&
            IsGeneratorRunning &&
            !HasActiveBeaconFaults();

        isBeaconPowered = shouldBePowered;

        if (lighthouseBeacon != null)
        {
            lighthouseBeacon.SetPowered(shouldBePowered);
        }
        else if (IsBeaconOn)
        {
            Debug.LogError(
                "[GameManager] LighthouseBeacon reference is missing!",
                this
            );
        }

        bool powerStateChanged = wasPowered != isBeaconPowered;

        if (powerStateChanged)
        {
            BeaconPoweredChanged?.Invoke(isBeaconPowered);

            Log(
                $"Beacon actual power is now " +
                $"{(isBeaconPowered ? "ON" : "OFF")}."
            );
        }

        // After startup, every change in actual beacon power must
        // update the fleet-wide navigation restriction.
        if (startupInitializationCompleted)
        {
            if (wasPowered && !isBeaconPowered)
            {
                // A new outage invalidates any previous clearance.
                isBeaconClearanceGranted = false;
            }

            UpdateBeaconNavigationRestriction();
        }
    }

    // =========================================================
    // BEACON NAVIGATION RESTRICTION
    // =========================================================

    private void InitializeBeaconNavigationState()
    {
        beaconNavigationInitialized = true;

        // At game start, an already operational beacon does not
        // require the player to send a separate clearance.
        isBeaconClearanceGranted = isBeaconPowered;

        UpdateBeaconNavigationRestriction();

        Log(
            $"Initial beacon navigation state. " +
            $"Operational: {isBeaconPowered}. " +
            $"Clearance granted: {isBeaconClearanceGranted}."
        );
    }

    private void UpdateBeaconNavigationRestriction()
    {
        bool shouldBlockFleet =
            !isBeaconPowered ||
            !isBeaconClearanceGranted;

        if (boatSpawner != null)
        {
            boatSpawner.SetGlobalMovementBlocker(
                BeaconUnavailableBlockerId,
                shouldBlockFleet
            );
        }
        else if (shouldBlockFleet)
        {
            LogWarning(
                "Beacon navigation restriction is active, " +
                "but BoatSpawner is not assigned."
            );
        }

        if (shouldBlockFleet)
        {
            QueueBeaconClearanceRequest();
        }
    }

    private void QueueBeaconClearanceRequest()
    {
        if (isBeaconClearanceGranted ||
            isBeaconClearanceRequestOutstanding)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(beaconUnavailableMessage) ||
            string.IsNullOrWhiteSpace(beaconClearanceResponse))
        {
            LogWarning(
                "Beacon clearance message or response text is empty."
            );

            return;
        }

        RadioMessageData message = new RadioMessageData(
            beaconUnavailableMessage,
            beaconClearanceRequiredFrequency,
            new string[]
            {
                beaconClearanceResponse
            },
            isBeaconClearanceRequest: true
        );

        pendingRadioMessages.Enqueue(message);

        isBeaconClearanceRequestOutstanding = true;

        Log(
            "Beacon clearance request queued. " +
            $"Required frequency: {beaconClearanceRequiredFrequency}."
        );

        DisplayNextRadioMessage();
    }

    private bool ApplyBeaconClearanceResponse()
    {
        // The player cannot grant clearance while the beacon is unavailable.

        if (!isBeaconPowered)
        {
            LogWarning(
                "Beacon clearance rejected: the lighthouse light " +
                "is still unavailable. Restore it before transmitting clearance."
            );

            // Remove and requeue the request so it appears again.
            // If other transmissions are waiting, normal queue order is respected.

            isBeaconClearanceRequestOutstanding = false;

            ClearRadioMessage();

            QueueBeaconClearanceRequest();

            return false;
        }

        isBeaconClearanceGranted = true;

        isBeaconClearanceRequestOutstanding = false;

        UpdateBeaconNavigationRestriction();

        BeaconNavigationClearanceGranted?.Invoke();

        Log(
            "Beacon clearance granted. All boats without other " +
            "active movement blockers may continue."
        );

        return true;
    }

    // =========================================================
    // BEACON ROTATION SPEED
    // =========================================================

    public void HandleBeaconSpeedPosition(int position)
    {
        SetBeaconSpeedStep(position);
    }

    public void SetBeaconSpeedStep(int step)
    {
        ApplyBeaconSpeedStep(
            Mathf.Clamp(step, 0, 6),
            true
        );
    }

    private void ApplyBeaconSpeedStep(int step, bool notify)
    {
        bool stateChanged = CurrentBeaconSpeedStep != step;

        CurrentBeaconSpeedStep = step;

        if (lighthouseBeacon != null)
        {
            lighthouseBeacon.SetRotationSpeedStep(step);
        }
        else
        {
            Debug.LogError(
                "[GameManager] LighthouseBeacon reference is missing!",
                this
            );
        }

        if (notify && stateChanged)
            BeaconSpeedChanged?.Invoke(step);

        Log($"Beacon speed set to step {step + 1}.");
    }

    // =========================================================
    // FOGHORN
    // =========================================================

    public void TriggerFoghorn()
    {
        if (foghornController == null)
        {
            LogWarning("FoghornController reference is missing.");
            return;
        }

        if (!IsCircuitFuseOk(PowerCircuit.Foghorn))
        {
            Log("Foghorn button pressed, but its fuse is blown.");
            return;
        }

        bool played = foghornController.PlayFoghorn();

        if (!played)
            return;

        FoghornTriggered?.Invoke();

        Log("Foghorn activated.");
    }

    // =========================================================
    // INTERIOR LIGHTS
    // =========================================================

    public void SetInteriorLights(bool powered)
    {
        ApplyInteriorLights(powered, true);
    }

    private void ApplyInteriorLights(bool powered, bool notify)
    {
        bool stateChanged = AreInteriorLightsOn != powered;

        // Remember the physical lever position during a generator outage.

        AreInteriorLightsOn = powered;

        ApplyInteriorLightsOutputPower();

        RecalculateGeneratorFuelConsumption();

        if (notify && stateChanged)
            InteriorLightsChanged?.Invoke(powered);

        Log(
            $"Interior light switch is now {(powered ? "ON" : "OFF")}. " +
            $"Actual power: {(areInteriorLightsPowered ? "ON" : "OFF")}."
        );
    }

    private void ApplyInteriorLightsOutputPower()
    {
        bool shouldBePowered =
            AreInteriorLightsOn &&
            IsGeneratorRunning &&
            IsCircuitFuseOk(PowerCircuit.InteriorLights);

        bool powerStateChanged =
            areInteriorLightsPowered != shouldBePowered;

        areInteriorLightsPowered = shouldBePowered;

        if (interiorLights != null)
        {
            foreach (Light interiorLight in interiorLights)
            {
                if (interiorLight != null)
                    interiorLight.enabled = shouldBePowered;
            }
        }

        if (powerStateChanged)
        {
            InteriorLightsPoweredChanged?.Invoke(
                areInteriorLightsPowered
            );

            Log(
                $"Interior lights actual power is now " +
                $"{(areInteriorLightsPowered ? "ON" : "OFF")}."
            );
        }
    }

    private void ApplyGeneratorPowerToConsumers()
    {
        ApplyBeaconOutputPower();

        ApplyInteriorLightsOutputPower();

        ApplyRadarOutputPower();
    }

    // =========================================================
    // RADAR
    // =========================================================

    public void SetRadarPower(bool powered)
    {
        ApplyRadarState(powered, true);
    }

    private void ApplyRadarState(bool powered, bool notify)
    {
        bool stateChanged = IsRadarOn != powered;

        // Remember the physical switch position during a generator outage.

        IsRadarOn = powered;

        ApplyRadarOutputPower();

        RecalculateGeneratorFuelConsumption();

        if (notify && stateChanged)
            RadarChanged?.Invoke(powered);

        Log(
            $"Radar switch is now {(powered ? "ON" : "OFF")}. " +
            $"Actual power: {(isRadarPowered ? "ON" : "OFF")}."
        );
    }

    private void ApplyRadarOutputPower()
    {
        bool shouldBePowered =
            IsRadarOn &&
            IsGeneratorRunning &&
            IsCircuitFuseOk(PowerCircuit.Radar);

        bool powerStateChanged = isRadarPowered != shouldBePowered;

        isRadarPowered = shouldBePowered;

        if (radarDisplay != null)
            radarDisplay.SetPowered(shouldBePowered);

        if (powerStateChanged)
        {
            RadarPoweredChanged?.Invoke(isRadarPowered);

            Log(
                $"Radar actual power is now " +
                $"{(isRadarPowered ? "ON" : "OFF")}."
            );
        }
    }

    // =========================================================
    // RADIO POWER
    // =========================================================

    public void SetRadioPower(bool powered)
    {
        ApplyRadioPower(powered, true);
    }

    private void ApplyRadioPower(bool powered, bool notify)
    {
        bool stateChanged = IsRadioOn != powered;

        IsRadioOn = powered;

        RefreshRadioPower();

        if (notify && stateChanged)
            RadioPowerChanged?.Invoke(powered);

        Log(
            $"Radio switch is now {(powered ? "ON" : "OFF")}. " +
            $"Actual power: {(IsRadioPowered ? "ON" : "OFF")}."
        );
    }

    /// <summary>
    /// Applies the radio's actual power (switch and fuse) to the
    /// indicator light and the display.
    /// </summary>
    private void RefreshRadioPower()
    {
        if (radioPowerIndicatorLight != null)
            radioPowerIndicatorLight.enabled = IsRadioPowered;

        if (IsRadioPowered)
            DisplayNextRadioMessage();
        else
            UpdateRadioUI();
    }

    // =========================================================
    // FUSES
    // =========================================================

    public bool IsCircuitFuseOk(PowerCircuit circuit)
    {
        int index = (int)circuit;

        return circuitFuseOk == null ||
               index < 0 ||
               index >= circuitFuseOk.Length ||
               circuitFuseOk[index];
    }

    /// <summary>
    /// Called by the FuseBox whenever a circuit's fuse changes
    /// (blown, removed or replaced). Re-applies power to that circuit.
    /// </summary>
    public void SetCircuitFuse(PowerCircuit circuit, bool fuseOk)
    {
        int index = (int)circuit;

        if (circuitFuseOk == null || circuitFuseOk.Length < 4)
            circuitFuseOk = new[] { true, true, true, true };

        if (circuitFuseOk[index] == fuseOk)
            return;

        circuitFuseOk[index] = fuseOk;

        switch (circuit)
        {
            case PowerCircuit.InteriorLights:
                ApplyInteriorLightsOutputPower();
                break;

            case PowerCircuit.Radio:
                RefreshRadioPower();
                break;

            case PowerCircuit.Radar:
                ApplyRadarOutputPower();
                break;

            case PowerCircuit.Foghorn:
                // Checked when the foghorn button is pressed.
                break;
        }

        RecalculateGeneratorFuelConsumption();

        CircuitFuseChanged?.Invoke(circuit, fuseOk);

        Log($"Fuse for {circuit} is now {(fuseOk ? "OK" : "BLOWN/MISSING")}.");
    }

    // =========================================================
    // RADIO FREQUENCY
    // =========================================================

    public void SetRadioFrequency(int frequency)
    {
        ApplyRadioFrequency(
            Mathf.Clamp(frequency, 0, 6),
            true
        );
    }

    private void ApplyRadioFrequency(int frequency, bool notify)
    {
        bool stateChanged = CurrentRadioFrequency != frequency;

        CurrentRadioFrequency = frequency;

        RegenerateDisplayedRadioText();

        UpdateRadioUI();

        if (notify && stateChanged)
            RadioFrequencyChanged?.Invoke(frequency);

        Log($"Radio frequency set to {frequency}.");
    }

    // =========================================================
    // RADIO INCOMING MESSAGES
    // =========================================================

    /// <summary>
    /// Queues an ordinary radio message that is not associated with a boat.
    /// </summary>
    public void ReceiveRadioMessage(
        string message,
        int requiredFrequency,
        string[] responseOptions)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            LogWarning("Received an empty radio message.");
            return;
        }

        if (responseOptions == null || responseOptions.Length == 0)
        {
            LogWarning("Radio message has no response options.");
            return;
        }

        if (requiredFrequency < 0 || requiredFrequency > 6)
        {
            LogWarning(
                "Radio message required frequency must be between 0 and 6."
            );

            return;
        }

        RadioMessageData newMessage = new RadioMessageData(
            message,
            requiredFrequency,
            responseOptions
        );

        pendingRadioMessages.Enqueue(newMessage);

        Log(
            $"Radio message queued. " +
            $"Required frequency: {requiredFrequency}. " +
            $"Queue size: {pendingRadioMessages.Count}."
        );

        DisplayNextRadioMessage();
    }

    /// <summary>
    /// Prepares and queues a boat-specific radio transmission.
    /// The chosen message, response phrases, response actions and boat
    /// reference are stored together.
    /// </summary>
    public void ReceiveBoatRadioTransmission(
        GameObject targetBoat,
        BoatRadioEncounter encounter)
    {
        if (targetBoat == null || encounter == null)
        {
            LogWarning(
                "Cannot receive boat transmission: boat or encounter is missing."
            );

            return;
        }

        if (!IsBoatTracked(targetBoat))
        {
            LogWarning(
                "Target boat is not tracked by BoatSpawner."
            );

            return;
        }

        if (!encounter.TryPrepareTransmission(
            out string message,
            out int requiredFrequency,
            out string[] responseTexts,
            out BoatRadioResponseOption[] responseActions,
            out string error))
        {
            Debug.LogError(
                $"[GameManager] Could not prepare transmission " +
                $"from '{encounter.name}': {error}",
                encounter
            );

            return;
        }

        if (requiredFrequency < 0 || requiredFrequency > 6)
        {
            LogWarning(
                $"Encounter '{encounter.name}' produced an invalid frequency."
            );

            return;
        }

        if (responseTexts == null ||
            responseActions == null ||
            responseTexts.Length == 0 ||
            responseTexts.Length != responseActions.Length)
        {
            LogWarning(
                $"Encounter '{encounter.name}' produced invalid response data."
            );

            return;
        }

        RadioMessageData newMessage = new RadioMessageData(
            message,
            requiredFrequency,
            responseTexts,
            targetBoat,
            responseActions
        );

        pendingRadioMessages.Enqueue(newMessage);

        Log(
            $"Boat transmission queued. " +
            $"Boat: {targetBoat.name}. " +
            $"Encounter: {encounter.name}. " +
            $"Required frequency: {requiredFrequency}. " +
            $"Queue size: {pendingRadioMessages.Count}."
        );

        DisplayNextRadioMessage();
    }

    private bool IsBoatTracked(GameObject boat)
    {
        if (boat == null || boatSpawner == null)
            return false;

        for (int i = 0; i < boatSpawner.ActiveBoatCount; i++)
        {
            if (boatSpawner.GetActiveBoat(i) == boat)
                return true;
        }

        return false;
    }

    private void DisplayNextRadioMessage()
    {
        if (!IsRadioPowered)
        {
            UpdateRadioUI();
            return;
        }

        if (CurrentRadioMessage != null)
        {
            UpdateRadioUI();
            return;
        }

        RadioMessageData nextMessage = null;

        // Skip boat messages whose target boats have been removed.
        while (pendingRadioMessages.Count > 0)
        {
            RadioMessageData candidate =
                pendingRadioMessages.Dequeue();

            if (candidate.IsBoatMessage &&
                !IsBoatTracked(candidate.TargetBoat))
            {
                Log(
                    "Skipping queued boat message because its target " +
                    "boat is no longer active."
                );

                continue;
            }

            nextMessage = candidate;
            break;
        }

        if (nextMessage == null)
        {
            currentRadioMessageData = null;

            UpdateRadioUI();

            return;
        }

        currentRadioMessageData = nextMessage;

        CurrentRadioMessage = nextMessage.Message;

        RequiredRadioFrequency = nextMessage.RequiredFrequency;

        CurrentRadioResponseOptions =
            (string[])nextMessage.ResponseOptions.Clone();

        SelectedRadioResponseIndex = -1;

        radioResponseAlreadySubmitted = false;

        RegenerateDisplayedRadioText();

        UpdateRadioUI();

        RadioMessageReceived?.Invoke(
            CurrentRadioMessage,
            (string[])CurrentRadioResponseOptions.Clone()
        );

        Log(
            $"Displaying radio message. " +
            $"Required frequency: {RequiredRadioFrequency}. " +
            $"Target boat: " +
            $"{(nextMessage.TargetBoat != null ? nextMessage.TargetBoat.name : "None")}. " +
            $"Beacon clearance request: {nextMessage.IsBeaconClearanceRequest}."
        );
    }

    public void ClearRadioMessage()
    {
        bool wasBeaconClearanceRequest =
            currentRadioMessageData != null &&
            currentRadioMessageData.IsBeaconClearanceRequest;

        CurrentRadioMessage = null;

        RequiredRadioFrequency = 0;

        currentRadioMessageData = null;

        displayedRadioMessage = "";

        displayedRadioResponseOptions = Array.Empty<string>();

        CurrentRadioResponseOptions = Array.Empty<string>();

        SelectedRadioResponseIndex = -1;

        radioResponseAlreadySubmitted = false;

        // If a clearance message was manually cleared before approval,
        // allow the GameManager to queue it again.
        if (wasBeaconClearanceRequest &&
            !isBeaconClearanceGranted)
        {
            isBeaconClearanceRequestOutstanding = false;
        }

        RadioResponseSelectionChanged?.Invoke(-1);

        DisplayNextRadioMessage();

        // Recreate a cleared beacon request if clearance is still required.
        if (wasBeaconClearanceRequest &&
            !isBeaconClearanceGranted)
        {
            QueueBeaconClearanceRequest();
        }

        Log("Current radio message cleared.");
    }

    // =========================================================
    // BOAT RADIO EVENT HANDLERS
    // =========================================================

    private void HandleBoatWaitingForInstruction(
        GameObject boat,
        Transform waypoint)
    {
        if (boat == null || waypoint == null)
            return;

        BoatRadioEncounter encounter =
            waypoint.GetComponent<BoatRadioEncounter>();

        if (encounter == null)
        {
            LogWarning(
                $"Waiting waypoint '{waypoint.name}' has no " +
                "BoatRadioEncounter component. The boat will remain waiting."
            );

            return;
        }

        ReceiveBoatRadioTransmission(
            boat,
            encounter
        );
    }

    private void HandleBoatRemoved(GameObject boat)
    {
        if (currentRadioMessageData == null ||
            !currentRadioMessageData.IsBoatMessage)
        {
            return;
        }

        if (currentRadioMessageData.TargetBoat != boat)
            return;

        Log(
            "The boat associated with the current radio message was removed. " +
            "Clearing its message."
        );

        ClearRadioMessage();
    }

    // =========================================================
    // RADIO RESPONSE SELECTION
    // =========================================================

    public void SelectRadioResponse(int optionIndex)
    {
        if (!IsRadioPowered || CurrentRadioMessage == null)
            return;

        if (radioResponseAlreadySubmitted)
            return;

        if (optionIndex < 0 ||
            optionIndex >= CurrentRadioResponseOptions.Length)
        {
            LogWarning("Invalid radio response option index.");
            return;
        }

        SelectedRadioResponseIndex = optionIndex;

        UpdateRadioUI();

        RadioResponseSelectionChanged?.Invoke(optionIndex);

        Log($"Selected response: {SelectedRadioResponse}");
    }

    // =========================================================
    // BOAT RADIO RESPONSE ACTIONS
    // =========================================================

    private bool ApplySelectedBoatRadioResponse(int optionIndex)
    {
        // Ordinary messages and fleet-wide clearance messages
        // do not use boat encounter response actions.

        if (currentRadioMessageData == null ||
            !currentRadioMessageData.IsBoatMessage)
        {
            return true;
        }

        GameObject targetBoat =
            currentRadioMessageData.TargetBoat;

        if (!IsBoatTracked(targetBoat))
        {
            LogWarning(
                "Cannot execute boat response: target boat is no longer active."
            );

            return false;
        }

        BoatRadioResponseOption[] responses =
            currentRadioMessageData.BoatResponseActions;

        if (responses == null ||
            optionIndex < 0 ||
            optionIndex >= responses.Length)
        {
            LogWarning("Invalid boat response action index.");
            return false;
        }

        BoatRadioResponseOption response = responses[optionIndex];

        if (response == null)
        {
            LogWarning("Selected boat response is missing.");
            return false;
        }

        bool succeeded;

        switch (response.Action)
        {
            case BoatRadioResponseAction.KeepWaiting:

                succeeded = true;
                break;

            case BoatRadioResponseAction.AssignRoute:

                succeeded =
                    response.RouteToAssign != null &&
                    boatSpawner.AssignRouteToBoat(
                        targetBoat,
                        response.RouteToAssign
                    );

                break;

            case BoatRadioResponseAction.ResumeCurrentRoute:

                succeeded =
                    boatSpawner.ResumeBoatRoute(targetBoat);

                break;

            default:

                succeeded = false;
                break;
        }

        if (!succeeded)
        {
            LogWarning(
                $"Could not execute response " +
                $"'{CurrentRadioResponseOptions[optionIndex]}' " +
                $"for boat '{targetBoat.name}'."
            );

            return false;
        }

        BoatRadioResponseApplied?.Invoke(
            targetBoat,
            response
        );

        Log(
            $"Boat response executed. " +
            $"Boat: {targetBoat.name}. " +
            $"Action: {response.Action}. " +
            $"Route: " +
            $"{(response.RouteToAssign != null ? response.RouteToAssign.name : "None")}."
        );

        return true;
    }

    // =========================================================
    // RADIO RESPONSE SUBMISSION
    // =========================================================

    public void SubmitRadioResponse()
    {
        if (!IsRadioPowered)
            return;

        if (CurrentRadioMessage == null)
        {
            LogWarning("No radio message to respond to.");
            return;
        }

        if (radioResponseAlreadySubmitted)
            return;

        // Require the correct frequency before transmitting.

        if (!IsRadioFrequencyCorrect)
        {
            LogWarning(
                "Cannot transmit: incorrect radio frequency."
            );

            return;
        }

        if (SelectedRadioResponse == null)
        {
            LogWarning("No radio response selected.");
            return;
        }

        string response = SelectedRadioResponse;

        // Beacon clearance has its own global validation.
        if (currentRadioMessageData != null &&
            currentRadioMessageData.IsBeaconClearanceRequest)
        {
            if (!ApplyBeaconClearanceResponse())
                return;
        }
        else
        {
            // Boat-specific response.
            if (!ApplySelectedBoatRadioResponse(
                SelectedRadioResponseIndex))
            {
                return;
            }
        }

        radioResponseAlreadySubmitted = true;

        RadioResponseSubmitted?.Invoke(response);

        Log($"Radio response sent: {response}");

        ClearRadioMessage();
    }

    // =========================================================
    // RADIO MESSAGE DISTORTION
    // =========================================================

    private void RegenerateDisplayedRadioText()
    {
        if (string.IsNullOrEmpty(CurrentRadioMessage))
        {
            displayedRadioMessage = "";

            displayedRadioResponseOptions = Array.Empty<string>();

            return;
        }

        displayedRadioMessage =
            GetDistortedMessage(CurrentRadioMessage);

        displayedRadioResponseOptions =
            new string[CurrentRadioResponseOptions.Length];

        for (int i = 0; i < CurrentRadioResponseOptions.Length; i++)
        {
            displayedRadioResponseOptions[i] =
                GetDistortedMessage(CurrentRadioResponseOptions[i]);
        }
    }

    private string GetDistortedMessage(string message)
    {
        int frequencyDifference = Mathf.Abs(
            CurrentRadioFrequency - RequiredRadioFrequency
        );

        if (frequencyDifference == 0)
            return message;

        float corruptionChance = Mathf.Clamp01(
            frequencyDifference * corruptionChancePerFrequencyStep
        );

        if (corruptionChance <= 0f)
            return message;

        char[] characters = message.ToCharArray();

        const string uppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        const string lowercase = "abcdefghijklmnopqrstuvwxyz";

        const string digits = "0123456789";

        for (int i = 0; i < characters.Length; i++)
        {
            char original = characters[i];

            string replacementCharacters;

            if (char.IsUpper(original))
                replacementCharacters = uppercase;
            else if (char.IsLower(original))
                replacementCharacters = lowercase;
            else if (char.IsDigit(original))
                replacementCharacters = digits;
            else
                continue;

            if (UnityEngine.Random.value >= corruptionChance)
                continue;

            char replacement;

            do
            {
                replacement = replacementCharacters[
                    UnityEngine.Random.Range(
                        0,
                        replacementCharacters.Length
                    )
                ];
            }
            while (replacement == original);

            characters[i] = replacement;
        }

        return new string(characters);
    }

    // =========================================================
    // RADIO UI
    // =========================================================

    private void UpdateRadioUI()
    {
        // The radio interface should ALWAYS remain visible.

        if (radioMessagePanel != null &&
            !radioMessagePanel.activeSelf)
        {
            radioMessagePanel.SetActive(true);
        }

        bool hasMessage =
            !string.IsNullOrEmpty(CurrentRadioMessage);

        // -----------------------------------------------------
        // RADIO OFF
        // -----------------------------------------------------

        if (!IsRadioPowered)
        {
            // Switched on but no power: the fuse is blown or missing.
            string offText = IsRadioOn ? "NO POWER" : "TURN ON RADIO";

            if (radioMessageText != null)
                radioMessageText.text = offText;

            if (radioFrequencyText != null)
                radioFrequencyText.text = IsRadioOn ? "NO POWER" : "RADIO OFF";

            if (radioResponseOptionTexts != null)
            {
                foreach (TMP_Text optionText in radioResponseOptionTexts)
                {
                    if (optionText == null)
                        continue;

                    optionText.text = offText;

                    optionText.color = normalResponseColor;
                }
            }

            return;
        }

        // -----------------------------------------------------
        // RADIO ON: FREQUENCY
        // -----------------------------------------------------

        if (radioFrequencyText != null)
        {
            radioFrequencyText.text =
                $"FREQ {CurrentRadioFrequency:00}";
        }

        // -----------------------------------------------------
        // RADIO ON: MESSAGE
        // -----------------------------------------------------

        if (radioMessageText != null)
        {
            radioMessageText.text = hasMessage
                ? displayedRadioMessage
                : "AWAITING TRANSMISSION...";
        }

        // -----------------------------------------------------
        // RADIO ON: RESPONSE OPTIONS
        // -----------------------------------------------------

        if (radioResponseOptionTexts == null)
            return;

        for (int i = 0; i < radioResponseOptionTexts.Length; i++)
        {
            TMP_Text optionText = radioResponseOptionTexts[i];

            if (optionText == null)
                continue;

            bool optionExists =
                hasMessage &&
                i < CurrentRadioResponseOptions.Length;

            optionText.text =
                optionExists &&
                i < displayedRadioResponseOptions.Length
                    ? displayedRadioResponseOptions[i]
                    : "";

            optionText.color =
                i == SelectedRadioResponseIndex && hasMessage
                    ? selectedResponseColor
                    : normalResponseColor;
        }
    }

    // =========================================================
    // MOCK RADIO MESSAGES
    // =========================================================

    private void QueueMockRadioMessages()
    {
        ReceiveRadioMessage(
            "This is fishing vessel 04. We are approaching the western channel. Visibility is deteriorating. Requesting navigation instructions.",
            5,
            new string[]
            {
                "Proceed through the western channel.",
                "Change course to the eastern channel.",
                "Remain outside the channel until visibility improves."
            }
        );

        ReceiveRadioMessage(
            "Lighthouse keeper, this is cargo vessel 12. We have spotted unusual debris near the southern reef. Is the passage safe?",
            1,
            new string[]
            {
                "Continue at reduced speed.",
                "Turn around and use the northern route.",
                "Proceed carefully. The southern passage is clear."
            }
        );

        ReceiveRadioMessage(
            "This is coastal patrol. We are requesting confirmation that the lighthouse beacon is operational.",
            3,
            new string[]
            {
                "Beacon is operational.",
                "Beacon is currently malfunctioning.",
                "Unable to confirm beacon status."
            }
        );

        Log("Three mock radio transmissions queued.");
    }

    // =========================================================
    // LOGGING
    // =========================================================

    private void Log(string message)
    {
        if (enableDebugLogs)
        {
            Debug.Log(
                $"[GameManager] {message}",
                this
            );
        }
    }

    private void LogWarning(string message)
    {
        if (enableDebugLogs)
        {
            Debug.LogWarning(
                $"[GameManager] {message}",
                this
            );
        }
    }
}
