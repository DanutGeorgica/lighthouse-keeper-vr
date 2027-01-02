
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Visual (text-free) tutorial.
///
/// Step 1 - Beacon: highlight the key switch until the beacon is on.
/// Step 2 - Radio:  power switch -> frequency knob -> response options
///                  -> transmit button, until beacon clearance is granted.
/// Step 3 - Faults: the first time each warning-light fault appears
///                  (lens cleaning, mechanical, out of fuel, blown fuse), highlight
///                  its warning light, then the tool, then the target.
/// Step 4 - Boats:  the first boat radio message: radio steps, plus the
///                  radar (power lever, then reading the screen), the
///                  binoculars (with a marker over the waiting boat)
///                  and the compass before the answer is chosen.
///
/// What is highlighted is derived from the current game state every
/// frame ("first unmet condition"), never from a step counter, so the
/// highlight follows the player if they undo something, and steps the
/// player has already done ahead of time are skipped.
///
/// Faults appearing before the radio step is finished only light their
/// warning light; their lesson waits until the intro is done. Only one
/// lesson runs at a time, the rest are queued.
///
/// This script only reads LighthouseGameManager state; it never
/// changes gameplay.
/// </summary>
[DisallowMultipleComponent]
public class TutorialManager : MonoBehaviour
{
    private enum Lesson
    {
        LensCleaning,
        Mechanical,
        OutOfFuel,
        BoatGuidance,
        BlownFuse,
        GeneratorStall,
        FogBank,
        PowerLoad
    }

    // =========================================================
    // GENERAL
    // =========================================================

    [Header("General")]
    [Tooltip("Disable to skip the tutorial entirely (e.g. while testing).")]
    [SerializeField] private bool tutorialEnabled = true;

    /// <summary>Set by the start menu, before this component starts.</summary>
    public bool TutorialEnabled
    {
        get => tutorialEnabled;
        set => tutorialEnabled = value;
    }

    [Tooltip("Seconds after the scene starts before the first highlight.")]
    [SerializeField, Min(0f)] private float startDelay = 2f;

    [SerializeField] private LighthouseGameManager gameManager;

    // =========================================================
    // STEP 1 + 2: BEACON AND RADIO
    // =========================================================

    [Header("Beacon")]
    [SerializeField] private TutorialHighlight beaconKeySwitch;

    [Header("Radio")]
    [SerializeField] private TutorialHighlight radioPowerSwitch;

    [SerializeField] private TutorialHighlight radioFrequencyKnob;

    [SerializeField] private TutorialHighlight radioResponseOptions;

    [SerializeField] private TutorialHighlight radioTransmitButton;

    // =========================================================
    // WARNING LIGHTS
    // =========================================================

    [Header("Control Panel Warning Lights")]
    [SerializeField] private TutorialHighlight fresnelWarningLight;

    [SerializeField] private TutorialHighlight mechanicalWarningLight;

    [SerializeField] private TutorialHighlight generatorWarningLight;

    [Tooltip("The player must look at the warning light for this long.")]
    [SerializeField, Min(0f)] private float warningLookDuration = 2.5f;

    [Tooltip("Maximum angle between gaze and the light to count as looking.")]
    [SerializeField, Range(5f, 45f)] private float warningLookAngle = 20f;

    [Tooltip("Move on from the warning light after this long regardless.")]
    [SerializeField, Min(0f)] private float warningMaximumDuration = 15f;

    // =========================================================
    // LENS CLEANING
    // =========================================================

    [Header("Lens Cleaning")]
    [Tooltip("The lens brake on the control panel.")]
    [SerializeField] private TutorialHighlight lensBrakeLever;

    [SerializeField] private LighthouseBeacon lensBeacon;

    [SerializeField] private TutorialHighlight cleaningCloth;

    [Tooltip("Optional. Found on the cloth highlight if empty.")]
    [SerializeField] private XRGrabInteractable cleaningClothGrab;

    [SerializeField] private FresnelDirtSpawner fresnelDirtSpawner;

    [SerializeField] private float dirtMarkerHeight = 0.09f;

    [SerializeField] private float dirtMarkerSize = 0.05f;

    // =========================================================
    // MECHANICAL
    // =========================================================

    [Header("Mechanical Fault")]
    [SerializeField] private TutorialHighlight wrench;

    [Tooltip("Optional. Found on the wrench highlight if empty.")]
    [SerializeField] private WrenchController wrenchController;

    [SerializeField] private MechanicalFaultController mechanicalFault;

    [SerializeField] private float boltMarkerHeight = 0.07f;

    [SerializeField] private float boltMarkerSize = 0.04f;

    // =========================================================
    // GENERATOR
    // =========================================================

    [Header("Fuse Box")]
    [SerializeField] private FuseBox fuseBox;

    [SerializeField] private TutorialHighlight fuseWarningLight;

    [Tooltip("Highlight on the power box door (panel + handle).")]
    [SerializeField] private TutorialHighlight powerBoxDoor;

    [SerializeField] private HingeJoint powerBoxDoorHinge;

    [Tooltip("The door counts as open beyond this hinge angle, in degrees.")]
    [SerializeField, Range(5f, 100f)] private float powerBoxDoorOpenAngle = 35f;

    [SerializeField] private float fuseMarkerHeight = 0.04f;

    [SerializeField] private float fuseMarkerSize = 0.025f;

    [Header("Generator")]
    [SerializeField] private TutorialHighlight jerrycan;

    [Tooltip("Optional. Found on the jerrycan highlight if empty.")]
    [SerializeField] private XRGrabInteractable jerrycanGrab;

    [SerializeField] private TutorialHighlight generatorFiller;

    [SerializeField] private TutorialHighlight generatorPullCord;

    [Tooltip("Optional. Found in the scene if empty. Its fault is the " +
             "engine stall taught after the fuel lesson.")]
    [SerializeField] private GeneratorStall generatorStall;

    [Tooltip("The fuel drum's highlight (marker over the tray). After the " +
             "generator is running again, a low jerrycan is taken there.")]
    [SerializeField] private TutorialHighlight fuelStationHighlight;

    [Tooltip("Optional. Found on the fuel station highlight if empty.")]
    [SerializeField] private FuelStation fuelStation;

    [Tooltip("The refill step is taught if the can is below this " +
             "fraction once the generator runs again.")]
    [SerializeField, Range(0f, 1f)] private float canRefillLessonBelow = 0.5f;

    // =========================================================
    // BOAT GUIDANCE
    // =========================================================

    [Header("Weather")]
    [Tooltip("Optional. Found in the scene if empty. Kept clear until " +
             "the fault lessons are done.")]
    [SerializeField] private WeatherSystem weatherSystem;

    [Tooltip("Optional. Found in the scene if empty. The last lesson " +
             "brings in a fog bank while a boat approaches; the foghorn " +
             "gets it moving again.")]
    [SerializeField] private FogNavigation fogNavigation;

    [Tooltip("The fog lamp on the control panel.")]
    [SerializeField] private TutorialHighlight fogWarningLight;

    [Tooltip("The foghorn button on the control panel.")]
    [SerializeField] private TutorialHighlight foghornButton;

    // =========================================================
    // POWER LOAD
    // =========================================================

    [Header("Power Load")]
    [SerializeField] private PowerLoad powerLoad;

    [Tooltip("The load dial on the control panel.")]
    [SerializeField] private TutorialHighlight loadGauge;

    [Tooltip("Pointed at while too much is switched on.")]
    [SerializeField] private TutorialHighlight interiorLightsLever;

    [Tooltip("Pointed at instead if the lights are already off and it's still too much.")]
    [SerializeField] private TutorialHighlight beaconSpeedKnob;

    [Header("Boat Guidance")]
    [SerializeField] private BoatSpawner boatSpawner;

    [SerializeField] private TutorialHighlight radarPowerLever;

    [Tooltip("Highlight on the radar unit, shown while it should be read.")]
    [SerializeField] private TutorialHighlight radar;

    [Tooltip("Centre of the radar screen, used to tell if the player looks at it.")]
    [SerializeField] private Transform radarScreen;

    [Tooltip(
        "Seconds the player must look at the working radar to count as " +
        "having read it. Counted from the start of the scene, so reading " +
        "it before the first boat calls skips the step."
    )]
    [SerializeField, Min(0f)] private float radarLookDuration = 2f;

    [SerializeField, Range(5f, 45f)] private float radarLookAngle = 20f;

    [SerializeField] private TutorialHighlight binoculars;

    [SerializeField] private TutorialHighlight compass;

    [Tooltip("Gap above the waiting boat's mesh, in metres.")]
    [SerializeField] private float boatMarkerHeight = 3f;

    [SerializeField] private float boatMarkerSize = 3f;

    // =========================================================
    // OFF-SCREEN SOUND CUE
    // =========================================================

    [Header("Off-Screen Sound Cue")]
    [SerializeField] private bool playOffScreenPing = true;

    [Tooltip("Optional. A short chime is generated if empty.")]
    [SerializeField] private AudioClip pingClip;

    [SerializeField, Range(0f, 1f)] private float pingVolume = 0.5f;

    [SerializeField, Min(0.5f)] private float pingInterval = 4f;

    [Tooltip("Targets further than this from the view centre count as off-screen.")]
    [SerializeField, Range(10f, 90f)] private float offScreenAngle = 45f;

    // =========================================================
    // TUTORIAL COMPLETE
    // =========================================================

    [Header("Tutorial Complete")]
    [Tooltip("The shift chalkboard. Once every lesson is done it is " +
             "pointed at until the player has looked at it.")]
    [SerializeField] private TutorialHighlight shiftBoard;

    [Tooltip("Seconds the player must look at the chalkboard.")]
    [SerializeField, Min(0f)] private float boardLookDuration = 2f;

    [Tooltip("The chalkboard is pointed at for at most this long.")]
    [SerializeField, Min(1f)] private float boardMaximumDuration = 30f;

    [Tooltip("Optional. A short rising chime is generated if empty.")]
    [SerializeField] private AudioClip completeClip;

    [SerializeField, Range(0f, 1f)] private float completeVolume = 0.6f;

    [Tooltip("Invoked once, when the tutorial is finished.")]
    public UnityEvent onTutorialCompleted;

    // =========================================================
    // FLOORS
    // =========================================================

    [Header("Floors")]
    [Tooltip("The lighthouse root. Targets within towerRadius of it " +
             "(horizontally) are inside the tower.")]
    [SerializeField] private Transform towerCenter;

    [SerializeField, Min(0.5f)] private float towerRadius = 4.8f;

    [Tooltip("World height of each floor, bottom to top " +
             "(generator room, control room, lantern room).")]
    [SerializeField] private float[] floorHeights = { 14.43f, 17.43f, 20.43f };

    [Tooltip("Ladder highlights for going up: element i leads from floor i " +
             "to floor i + 1. A target on a higher floor is replaced by " +
             "the ladder that leads towards it.")]
    [SerializeField] private TutorialHighlight[] laddersUp;

    [Tooltip("Ladder highlights for going down: element i leads from " +
             "floor i + 1 to floor i.")]
    [SerializeField] private TutorialHighlight[] laddersDown;

    // =========================================================
    // SCRIPTED FAULTS
    // =========================================================

    [Header("Scripted Faults")]
    [Tooltip(
        "While the tutorial runs, random faults are paused and the " +
        "tutorial triggers each fault itself, one at a time, in order. " +
        "Random faults resume once every fault lesson is done."
    )]
    [SerializeField] private bool scriptFaults = true;

    [Tooltip("Seconds of calm between one lesson finishing and the next fault.")]
    [SerializeField, Min(0f)] private float lessonGap = 20f;

    [Tooltip(
        "If the first boat lesson hasn't happened this long after the " +
        "intro (e.g. the boat sank), start the fault lessons anyway."
    )]
    [SerializeField, Min(0f)] private float boatLessonWaitLimit = 180f;

    [SerializeField] private string lensFaultId = "FresnelCleaning";

    [SerializeField] private GeneratorController generator;

    [Tooltip(
        "For the out-of-fuel lesson the tank is drained so the generator " +
        "runs dry after roughly this many seconds."
    )]
    [SerializeField, Min(1f)] private float tutorialFuelSeconds = 5f;

    // =========================================================
    // DEBUG
    // =========================================================

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private bool introCompleted;

    [SerializeField] private string scriptedFaultInfo = "";

    [SerializeField] private string currentLessonName = "None";

    [SerializeField] private string currentTargetsInfo = "";

    [SerializeField] private bool tutorialCompleted;

    // =========================================================
    // RUNTIME STATE
    // =========================================================

    private readonly HashSet<Lesson> taughtLessons = new HashSet<Lesson>();

    private readonly List<Lesson> pendingLessons = new List<Lesson>();

    private Lesson? currentLesson;

    private bool lessonWarningDone;

    private float lessonWarningTimer;

    private float lessonWarningLookTimer;

    private bool lessonProblemFixed;

    private HashSet<TutorialHighlight> activeTargets =
        new HashSet<TutorialHighlight>();

    private HashSet<TutorialHighlight> nextTargets =
        new HashSet<TutorialHighlight>();

    private readonly List<KeyValuePair<FresnelDirtSpot, TutorialHighlight>>
        dirtSpotHighlights =
            new List<KeyValuePair<FresnelDirtSpot, TutorialHighlight>>();

    private readonly List<KeyValuePair<WrenchRepairPoint, TutorialHighlight>>
        boltHighlights =
            new List<KeyValuePair<WrenchRepairPoint, TutorialHighlight>>();

    private JerrycanFuelPourer jerrycanPourer;
    private bool canRefillStep;

    private readonly Dictionary<Fuse, TutorialHighlight> fuseHighlights =
        new Dictionary<Fuse, TutorialHighlight>();

    private readonly Dictionary<XRSocketInteractor, TutorialHighlight>
        slotHighlights = new Dictionary<XRSocketInteractor, TutorialHighlight>();

    // Boats waiting at a radio-encounter waypoint whose message has
    // not been answered yet.
    private readonly HashSet<GameObject> boatsAwaitingAnswer =
        new HashSet<GameObject>();

    private readonly Dictionary<GameObject, TutorialHighlight>
        boatHighlights = new Dictionary<GameObject, TutorialHighlight>();

    // Set once the first boat message has been answered; after that the
    // binoculars and compass are no longer part of the radio steps.
    private bool boatToolsIntroduced;

    // Scripted fault sequence (see UpdateScriptedFaults).
    private static readonly Lesson[] ScriptedFaultOrder =
    {
        Lesson.LensCleaning,
        Lesson.Mechanical,
        Lesson.BlownFuse,
        Lesson.OutOfFuel,
        Lesson.GeneratorStall,
        Lesson.FogBank,
        Lesson.PowerLoad
    };

    private bool faultsPausedByTutorial;

    private bool scriptedSequenceStarted;

    private PassageCoordinator passageCoordinator;

    private bool hazardsFrozenByTutorial;

    private bool respawnsPausedByTutorial;

    private bool weatherPausedByTutorial;

    private float fogBoatRequestTime = -999f;

    private bool powerLessonOpen;

    private float boardTimer;

    private float boardLookTimer;

    private AudioSource completeSource;

    private float scriptedTriggerTime;

    private int scriptedStep;

    private bool waitingForScriptedLesson;

    private float scriptedGapTimer;

    private float introCompletedTime = -1f;

    // Remembered from the start of the scene, so using a tool ahead of
    // time skips its step.
    private bool binocularsUsed;

    private bool compassUsed;

    private bool radarRead;

    private float radarLookTimer;

    private XRGrabInteractable binocularsGrab;

    private XRGrabInteractable compassGrab;

    private AudioSource pingSource;

    private float nextPingTime;

    private Camera cachedCamera;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Start()
    {
        if (gameManager == null)
            gameManager = LighthouseGameManager.Instance;

        if (gameManager == null)
        {
            Debug.LogError(
                "[Tutorial] No LighthouseGameManager found. Tutorial disabled.",
                this
            );

            enabled = false;
            return;
        }

        ResolveOptionalReferences();

        CreateDirtSpotHighlights();

        CreateBoltHighlights();

        CreateFuseHighlights();

        CreatePingSource();

        SubscribeToEvents();

        if (generator == null)
            generator = FindFirstObjectByType<GeneratorController>();

        // Random faults stay quiet until the tutorial has shown each one.
        if (tutorialEnabled && scriptFaults)
        {
            gameManager.AutomaticFaultsPaused = true;
            faultsPausedByTutorial = true;
        }

        if (tutorialEnabled)
        {
            // The first boat gets both passages clear...
            if (passageCoordinator == null)
                passageCoordinator = FindFirstObjectByType<PassageCoordinator>();

            if (passageCoordinator != null)
            {
                passageCoordinator.HazardsFrozen = true;
                hazardsFrozenByTutorial = true;
            }

            // ...and is the only boat until the lessons are done.
            if (boatSpawner != null)
            {
                boatSpawner.RespawnsPaused = true;
                respawnsPausedByTutorial = true;
            }

            // Clear weather until then too.
            if (weatherSystem == null)
                weatherSystem = FindFirstObjectByType<WeatherSystem>();

            if (weatherSystem != null)
            {
                weatherSystem.WeatherPaused = true;
                weatherPausedByTutorial = true;
            }
        }
    }

    /// <summary>
    /// Releases the hazards once the first boat has been dealt with, and
    /// further boats once the fault lessons are done.
    /// </summary>
    private void UpdateTutorialHolds()
    {
        if (!tutorialEnabled)
        {
            ReleaseHazards();
            ReleaseRespawns();
            return;
        }

        bool firstBoatDone =
            boatToolsIntroduced ||
            taughtLessons.Contains(Lesson.BoatGuidance) ||
            (introCompleted && Time.time - introCompletedTime >= boatLessonWaitLimit);

        if (firstBoatDone)
        {
            ReleaseHazards();

            // Without scripted faults there are no lessons to wait for.
            if (!scriptFaults)
                ReleaseRespawns();
        }
    }

    private void ReleaseHazards()
    {
        if (!hazardsFrozenByTutorial)
            return;

        hazardsFrozenByTutorial = false;

        if (passageCoordinator != null)
            passageCoordinator.HazardsFrozen = false;

        Log("First boat done. Drifting hazards released.");
    }

    private void ReleaseWeather()
    {
        if (!weatherPausedByTutorial)
            return;

        weatherPausedByTutorial = false;

        if (weatherSystem != null)
            weatherSystem.WeatherPaused = false;

        Log("Weather released.");
    }

    private void ReleaseRespawns()
    {
        // The weather is held for exactly as long as the extra boats.
        ReleaseWeather();

        if (!respawnsPausedByTutorial)
            return;

        respawnsPausedByTutorial = false;

        if (boatSpawner != null)
            boatSpawner.RespawnsPaused = false;

        Log("Further boats released.");
    }

    private void OnDestroy()
    {
        UnsubscribeFromEvents();
    }

    private void SubscribeToEvents()
    {
        if (boatSpawner == null)
            boatSpawner = FindFirstObjectByType<BoatSpawner>();

        if (boatSpawner != null)
        {
            boatSpawner.BoatWaitingForInstruction += HandleBoatWaiting;
            boatSpawner.BoatRemoved += HandleBoatRemoved;
        }

        gameManager.BoatRadioResponseApplied += HandleBoatAnswered;

        if (binocularsGrab != null)
            binocularsGrab.selectEntered.AddListener(HandleBinocularsGrabbed);

        if (compassGrab != null)
            compassGrab.selectEntered.AddListener(HandleCompassGrabbed);
    }

    private void UnsubscribeFromEvents()
    {
        if (boatSpawner != null)
        {
            boatSpawner.BoatWaitingForInstruction -= HandleBoatWaiting;
            boatSpawner.BoatRemoved -= HandleBoatRemoved;
        }

        if (gameManager != null)
            gameManager.BoatRadioResponseApplied -= HandleBoatAnswered;

        if (binocularsGrab != null)
            binocularsGrab.selectEntered.RemoveListener(HandleBinocularsGrabbed);

        if (compassGrab != null)
            compassGrab.selectEntered.RemoveListener(HandleCompassGrabbed);
    }

    private void ResolveOptionalReferences()
    {
        if (binoculars != null)
        {
            binocularsGrab =
                binoculars.GetComponentInParent<XRGrabInteractable>();
        }

        if (compass != null)
        {
            compassGrab =
                compass.GetComponentInParent<XRGrabInteractable>();
        }

        if (cleaningClothGrab == null && cleaningCloth != null)
        {
            cleaningClothGrab =
                cleaningCloth.GetComponentInParent<XRGrabInteractable>();
        }

        if (jerrycanGrab == null && jerrycan != null)
        {
            jerrycanGrab =
                jerrycan.GetComponentInParent<XRGrabInteractable>();
        }

        if (generatorStall == null)
            generatorStall = FindFirstObjectByType<GeneratorStall>();

        if (fogNavigation == null)
            fogNavigation = FindFirstObjectByType<FogNavigation>();

        if (fuelStation == null && fuelStationHighlight != null)
            fuelStation = fuelStationHighlight.GetComponentInParent<FuelStation>();

        if (jerrycanGrab != null)
            jerrycanPourer = jerrycanGrab.GetComponent<JerrycanFuelPourer>();

        if (wrenchController == null && wrench != null)
        {
            wrenchController =
                wrench.GetComponentInParent<WrenchController>();
        }
    }

    private void CreateDirtSpotHighlights()
    {
        if (fresnelDirtSpawner == null)
            return;

        // Dirt spots are decals: no mesh to outline, marker only.
        foreach (FresnelDirtSpot spot in
                 fresnelDirtSpawner.GetComponentsInChildren<FresnelDirtSpot>(true))
        {
            TutorialHighlight highlight = GetOrAddHighlight(
                spot.gameObject,
                null,
                spot.transform,
                dirtMarkerHeight,
                dirtMarkerSize
            );

            dirtSpotHighlights.Add(
                new KeyValuePair<FresnelDirtSpot, TutorialHighlight>(
                    spot,
                    highlight
                )
            );
        }
    }

    private void CreateBoltHighlights()
    {
        if (mechanicalFault == null)
            return;

        foreach (WrenchRepairPoint bolt in mechanicalFault.RepairPoints)
        {
            if (bolt == null)
                continue;

            Transform visual = bolt.BoltVisual != null
                ? bolt.BoltVisual
                : bolt.transform;

            Renderer[] renderers =
                visual.GetComponentsInChildren<MeshRenderer>(true);

            TutorialHighlight highlight = GetOrAddHighlight(
                bolt.gameObject,
                renderers,
                visual,
                boltMarkerHeight,
                boltMarkerSize
            );

            boltHighlights.Add(
                new KeyValuePair<WrenchRepairPoint, TutorialHighlight>(
                    bolt,
                    highlight
                )
            );
        }
    }

    private static TutorialHighlight GetOrAddHighlight(
        GameObject owner,
        Renderer[] renderers,
        Transform markerAnchor,
        float markerHeight,
        float markerSize)
    {
        // Respect a highlight that was already set up by hand.
        TutorialHighlight existing = owner.GetComponent<TutorialHighlight>();

        if (existing != null)
            return existing;

        TutorialHighlight highlight =
            owner.AddComponent<TutorialHighlight>();

        highlight.ConfigureRuntime(
            renderers,
            true,
            markerAnchor,
            markerHeight,
            markerSize
        );

        return highlight;
    }

    // =========================================================
    // UPDATE
    // =========================================================

    private void Update()
    {
        nextTargets.Clear();

        TrackRadarReading();

        if (tutorialEnabled &&
            Time.timeSinceLevelLoad >= startDelay)
        {
            EvaluateTutorial();
            UpdateScriptedFaults();
            UpdateCompletion();
        }

        // Tutorial switched off at runtime: hand faults back to the game.
        if (!tutorialEnabled && faultsPausedByTutorial)
            ResumeAutomaticFaults();

        UpdateTutorialHolds();

        ApplyTargets();

        UpdatePing();
    }

    private void EvaluateTutorial()
    {
        DetectNewProblems();

        if (!introCompleted && gameManager.IsBeaconClearanceGranted)
        {
            introCompleted = true;
            introCompletedTime = Time.time;

            Log("Intro completed (beacon on, clearance transmitted).");
        }

        // The beacon switch is on but something else (fuel, a fault)
        // keeps it dark. Let the matching lesson take over.
        bool beaconBlocked =
            gameManager.IsBeaconOn && !gameManager.IsBeaconPowered;

        if (!introCompleted && !beaconBlocked)
        {
            AddBeaconAndRadioTargets();
            return;
        }

        UpdateLessons();
    }

    // =========================================================
    // SCRIPTED FAULTS
    // =========================================================

    /// <summary>
    /// Triggers the tutorial's faults one at a time: each fault only fires
    /// once the previous lesson (including its wrap-up) has finished and a
    /// short calm period has passed. When every fault has been taught,
    /// random faults resume.
    /// </summary>
    private void UpdateScriptedFaults()
    {
        if (!faultsPausedByTutorial)
            return;

        if (scriptedStep >= ScriptedFaultOrder.Length)
        {
            ResumeAutomaticFaults();
            return;
        }

        Lesson lesson = ScriptedFaultOrder[scriptedStep];

        // Waiting for the lesson of the fault we just triggered.
        if (waitingForScriptedLesson)
        {
            if (!taughtLessons.Contains(lesson))
            {
                // The fault didn't take (e.g. it was cancelled because the
                // bolts were busy): try again after a short pause.
                float retryAfter = lesson == Lesson.OutOfFuel
                    ? tutorialFuelSeconds * 2f
                    : 3f;

                bool lessonUnderway =
                    currentLesson == lesson ||
                    pendingLessons.Contains(lesson) ||
                    IsLessonProblemActive(lesson) ||
                    (lesson == Lesson.FogBank && IsFogLessonSetUp());

                if (!lessonUnderway && Time.time - scriptedTriggerTime > retryAfter)
                {
                    waitingForScriptedLesson = false;
                    scriptedGapTimer = 5f;
                    Log($"Scripted fault for {lesson} didn't take. Retrying.");
                }

                return;
            }

            waitingForScriptedLesson = false;
            scriptedStep++;
            scriptedGapTimer = lessonGap;
            scriptedFaultInfo = $"{lesson} done";
            return;
        }

        // Only start once the intro and the first boat are dealt with,
        // and nothing else is being taught.
        if (!introCompleted || currentLesson != null || pendingLessons.Count > 0)
            return;

        bool boatLessonDone =
            boatToolsIntroduced ||
            taughtLessons.Contains(Lesson.BoatGuidance) ||
            Time.time - introCompletedTime >= boatLessonWaitLimit;

        if (!boatLessonDone)
        {
            scriptedFaultInfo = "Waiting for the first boat";
            return;
        }

        // First time through: the same calm period after the boat lesson.
        if (!scriptedSequenceStarted)
        {
            scriptedSequenceStarted = true;
            scriptedGapTimer = lessonGap;
        }

        if (scriptedGapTimer > 0f)
        {
            scriptedGapTimer -= Time.deltaTime;
            scriptedFaultInfo = $"Next: {lesson} in {scriptedGapTimer:F0}s";
            return;
        }

        // Already taught (e.g. it happened before the sequence got here).
        if (taughtLessons.Contains(lesson))
        {
            scriptedStep++;
            return;
        }

        if (TriggerScriptedFault(lesson))
        {
            waitingForScriptedLesson = true;
            scriptedTriggerTime = Time.time;
            scriptedFaultInfo = $"{lesson} triggered";
            Log($"Scripted fault triggered: {lesson}.");
        }
    }

    private bool TriggerScriptedFault(Lesson lesson)
    {
        switch (lesson)
        {
            case Lesson.LensCleaning:
                return TriggerOrSkip(lensFaultId, lesson);

            case Lesson.Mechanical:
                return TriggerOrSkip(
                    mechanicalFault != null ? mechanicalFault.FaultId : null,
                    lesson
                );

            case Lesson.BlownFuse:
                return TriggerOrSkip(
                    fuseBox != null ? fuseBox.FaultId : null,
                    lesson
                );

            case Lesson.OutOfFuel:
                return DrainGeneratorForLesson();

            case Lesson.GeneratorStall:
                return TriggerOrSkip(
                    generatorStall != null ? generatorStall.FaultId : null,
                    lesson
                );

            case Lesson.FogBank:
                return BringInFogForLesson();

            case Lesson.PowerLoad:
                return OpenPowerLesson();
        }

        return false;
    }

    /// <summary>
    /// Triggers a fault; if it cannot be triggered (missing or disabled),
    /// its lesson is skipped so the sequence doesn't get stuck.
    /// </summary>
    private bool TriggerOrSkip(string faultId, Lesson lesson)
    {
        if (!string.IsNullOrEmpty(faultId) &&
            (gameManager.IsFaultActive(faultId) || gameManager.TriggerFault(faultId)))
        {
            return true;
        }

        Log($"Could not trigger the fault for {lesson}. Skipping its lesson.");
        taughtLessons.Add(lesson);
        scriptedStep++;
        return false;
    }

    /// <summary>
    /// Leaves just enough fuel for the generator to run dry shortly.
    /// Only waits if the generator isn't running right now.
    /// </summary>
    private bool DrainGeneratorForLesson()
    {
        if (generator == null)
        {
            Log("No generator found. Skipping the out-of-fuel lesson.");
            taughtLessons.Add(Lesson.OutOfFuel);
            scriptedStep++;
            return false;
        }

        if (generator.CurrentState == GeneratorController.GeneratorState.OutOfFuel)
            return true;

        if (!generator.IsRunning)
            return false;

        float perSecond = gameManager.GeneratorFuelConsumptionPerMinute / 60f;
        float keep = Mathf.Max(0.01f, perSecond * tutorialFuelSeconds);

        if (generator.CurrentFuel > keep)
            generator.ConsumeFuel(generator.CurrentFuel - keep);

        return true;
    }

    /// <summary>
    /// The fog bank is coming in while a boat is still on its way.
    /// </summary>
    private bool IsFogLessonSetUp()
    {
        return weatherSystem != null &&
               fogNavigation != null &&
               weatherSystem.CurrentState == WeatherSystem.WeatherState.FogBank &&
               fogNavigation.HasApproachingBoat;
    }

    /// <summary>
    /// The foghorn lesson needs a boat still approaching. Brings one in if
    /// there is none (the tutorial holds respawns), then fades in a fog
    /// bank so it loses its way. The boat can't run aground meanwhile.
    /// </summary>
    private bool BringInFogForLesson()
    {
        if (weatherSystem == null || fogNavigation == null)
        {
            Log("No weather or fog navigation found. Skipping the foghorn lesson.");
            taughtLessons.Add(Lesson.FogBank);
            scriptedStep++;
            return false;
        }

        if (IsFogLessonSetUp())
            return true;

        if (!fogNavigation.HasApproachingBoat)
        {
            if (boatSpawner == null)
            {
                Log("No boat spawner found. Skipping the foghorn lesson.");
                taughtLessons.Add(Lesson.FogBank);
                scriptedStep++;
                return false;
            }

            // Wait for any boat still around to leave, then call one in.
            if (boatSpawner.ActiveBoatCount == 0 &&
                Time.time - fogBoatRequestTime > 20f)
            {
                fogBoatRequestTime = Time.time;
                boatSpawner.SpawnNow();
                Log("Foghorn lesson: bringing in a boat.");
            }

            scriptedFaultInfo = "FogBank: waiting for an approaching boat";
            return false;
        }

        fogNavigation.GroundingPaused = true;
        weatherSystem.SetState(WeatherSystem.WeatherState.FogBank);
        return true;
    }

    /// <summary>
    /// Nothing breaks for this one: it shows the load dial and, if too much
    /// is switched on, what to do about it.
    /// </summary>
    private bool OpenPowerLesson()
    {
        if (powerLoad == null || loadGauge == null)
        {
            Log("No power load or dial found. Skipping the power lesson.");
            taughtLessons.Add(Lesson.PowerLoad);
            scriptedStep++;
            return false;
        }

        powerLessonOpen = true;
        powerLoad.Demonstrating = true;
        return true;
    }

    private void ClosePowerLesson()
    {
        powerLessonOpen = false;

        if (powerLoad != null)
            powerLoad.Demonstrating = false;
    }

    /// <summary>Lifts the tutorial's fog bank and lets boats run aground again.</summary>
    private void EndTutorialFog()
    {
        if (fogNavigation != null)
            fogNavigation.GroundingPaused = false;

        if (weatherSystem != null &&
            weatherSystem.CurrentState == WeatherSystem.WeatherState.FogBank)
        {
            weatherSystem.SetState(WeatherSystem.WeatherState.Clear);
        }
    }

    private void ResumeAutomaticFaults()
    {
        if (!faultsPausedByTutorial)
            return;

        faultsPausedByTutorial = false;
        gameManager.AutomaticFaultsPaused = false;
        ClosePowerLesson();

        if (fogNavigation != null)
            fogNavigation.GroundingPaused = false;
        scriptedFaultInfo = "All faults taught. Random faults resumed.";

        ReleaseHazards();
        ReleaseRespawns();

        Log("Every fault lesson done. Random faults resumed.");
    }

    // =========================================================
    // STEP 1 + 2: BEACON AND RADIO
    // =========================================================

    /// <summary>
    /// Highlights the first unmet condition on the way to a working
    /// beacon with clearance transmitted. Also used at the end of the
    /// lens and fuel lessons, which both revoke clearance.
    /// </summary>
    private void AddBeaconAndRadioTargets()
    {
        if (gameManager.IsBeaconClearanceGranted)
            return;

        if (!gameManager.IsBeaconOn)
        {
            AddTarget(beaconKeySwitch);
            return;
        }

        // Switch is on but the beacon is dark for another reason.
        if (!gameManager.IsBeaconPowered)
            return;

        AddRadioTargets();
    }

    /// <summary>
    /// Highlights the first unmet condition for answering whatever
    /// transmission is currently on the radio. While the first boat
    /// message has not been answered yet, the binoculars (with a marker
    /// over the boat) and the compass are added before the answer step.
    /// </summary>
    private void AddRadioTargets()
    {
        if (!gameManager.IsRadioOn)
        {
            AddTarget(radioPowerSwitch);
            return;
        }

        // Waiting for a transmission to be displayed.
        if (gameManager.CurrentRadioMessage == null)
            return;

        if (!gameManager.IsRadioFrequencyCorrect)
        {
            AddTarget(radioFrequencyKnob);
            return;
        }

        GameObject boat = gameManager.CurrentRadioTargetBoat;

        bool introduceBoatTools =
            boat != null && !boatToolsIntroduced;

        bool answerSelected =
            gameManager.SelectedRadioResponseIndex >= 0;

        if (introduceBoatTools)
        {
            // Shown until the answer is sent, so the player always
            // knows which boat they are talking to.
            AddTarget(GetBoatHighlight(boat));

            // Choosing an answer straight away skips the tools.
            if (!answerSelected)
            {
                // Radar first: it shows where the boat is.
                if (!radarRead)
                {
                    if (!gameManager.IsRadarOn)
                    {
                        AddTarget(radarPowerLever);
                        return;
                    }

                    // Switched on and working: read it. Switched on but
                    // without power (generator off): skip, there is
                    // nothing to read.
                    if (gameManager.IsRadarPowered)
                    {
                        AddTarget(radar);
                        return;
                    }
                }

                if (!binocularsUsed && !IsHeld(binocularsGrab))
                {
                    AddTarget(binoculars);
                    return;
                }

                if (!compassUsed && !IsHeld(compassGrab))
                {
                    AddTarget(compass);
                    return;
                }
            }
        }

        if (!answerSelected)
        {
            AddTarget(radioResponseOptions);
            return;
        }

        AddTarget(radioTransmitButton);
    }

    // =========================================================
    // STEP 4: BOAT GUIDANCE
    // =========================================================

    private void HandleBoatWaiting(GameObject boat, Transform waypoint)
    {
        // Only waypoints with an encounter send a radio message
        // (same rule as LighthouseGameManager).
        if (boat == null ||
            waypoint == null ||
            waypoint.GetComponent<BoatRadioEncounter>() == null)
        {
            return;
        }

        boatsAwaitingAnswer.Add(boat);
    }

    private void HandleBoatAnswered(
        GameObject boat,
        BoatRadioResponseOption response)
    {
        boatsAwaitingAnswer.Remove(boat);

        if (!boatToolsIntroduced)
        {
            // The first answered boat message counts, guided or not.
            boatToolsIntroduced = true;

            Log("First boat message answered.");
        }
    }

    private void HandleBoatRemoved(GameObject boat)
    {
        boatsAwaitingAnswer.Remove(boat);
        boatHighlights.Remove(boat);
    }

    /// <summary>
    /// Runs every frame from the start of the scene (even before the
    /// tutorial starts or while it is disabled), so reading the radar
    /// ahead of time skips the radar step later.
    /// </summary>
    private void TrackRadarReading()
    {
        if (radarRead || radarScreen == null || gameManager == null)
            return;

        // Only looking at a working radar counts.
        if (!gameManager.IsRadarPowered)
            return;

        if (IsLookingAt(radarScreen.position, radarLookAngle))
            radarLookTimer += Time.deltaTime;

        if (radarLookTimer >= radarLookDuration)
        {
            radarRead = true;

            Log("Radar has been read.");
        }
    }

    private void HandleBinocularsGrabbed(
        UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs args)
    {
        binocularsUsed = true;
    }

    private void HandleCompassGrabbed(
        UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs args)
    {
        compassUsed = true;
    }

    private TutorialHighlight GetBoatHighlight(GameObject boat)
    {
        if (boat == null)
            return null;

        if (boatHighlights.TryGetValue(boat, out TutorialHighlight existing) &&
            existing != null)
        {
            return existing;
        }

        // Boats are too far away for an outline: large marker only.
        TutorialHighlight highlight = GetOrAddHighlight(
            boat,
            null,
            boat.transform,
            boatMarkerHeight,
            boatMarkerSize
        );

        boatHighlights[boat] = highlight;

        return highlight;
    }

    private void UpdateBoatLesson()
    {
        // The beacon clearance message may be ahead of the boat's in
        // the radio queue; guide through it first if needed.
        if (!gameManager.IsBeaconClearanceGranted)
            AddBeaconAndRadioTargets();
        else
            AddRadioTargets();
    }

    // =========================================================
    // STEP 3: FAULT LESSONS
    // =========================================================

    private void DetectNewProblems()
    {
        TryQueueLesson(Lesson.LensCleaning);
        TryQueueLesson(Lesson.Mechanical);
        TryQueueLesson(Lesson.OutOfFuel);
        TryQueueLesson(Lesson.BoatGuidance);
        TryQueueLesson(Lesson.BlownFuse);
        TryQueueLesson(Lesson.GeneratorStall);
        TryQueueLesson(Lesson.FogBank);
        TryQueueLesson(Lesson.PowerLoad);
    }

    private void TryQueueLesson(Lesson lesson)
    {
        if (taughtLessons.Contains(lesson) ||
            pendingLessons.Contains(lesson) ||
            currentLesson == lesson)
        {
            return;
        }

        bool appeared = lesson switch
        {
            Lesson.LensCleaning => gameManager.IsFresnelCleaningRequired,
            Lesson.Mechanical => IsMechanicalFaultActive(),
            Lesson.OutOfFuel =>
                gameManager.CurrentGeneratorState ==
                GeneratorController.GeneratorState.OutOfFuel,
            Lesson.BoatGuidance => IsLessonProblemActive(lesson),
            Lesson.BlownFuse => IsLessonProblemActive(lesson),
            Lesson.GeneratorStall => IsLessonProblemActive(lesson),
            Lesson.FogBank => IsLessonProblemActive(lesson),
            Lesson.PowerLoad => IsLessonProblemActive(lesson),
            _ => false
        };

        if (!appeared)
            return;

        pendingLessons.Add(lesson);

        Log($"Problem appeared for the first time: {lesson}. Lesson queued.");
    }

    private bool IsLessonProblemActive(Lesson lesson)
    {
        return lesson switch
        {
            Lesson.LensCleaning => gameManager.IsFresnelCleaningRequired,
            Lesson.Mechanical => IsMechanicalFaultActive(),
            Lesson.OutOfFuel =>
                !gameManager.IsGeneratorRunning || IsCanRefillPending(),
            Lesson.BlownFuse =>
                fuseBox != null && gameManager.IsFaultActive(fuseBox.FaultId),
            Lesson.BoatGuidance =>
                !boatToolsIntroduced && boatsAwaitingAnswer.Count > 0,
            Lesson.GeneratorStall =>
                generatorStall != null &&
                gameManager.IsFaultActive(generatorStall.FaultId),
            Lesson.FogBank =>
                fogNavigation != null && fogNavigation.AnyBoatLost,
            Lesson.PowerLoad => powerLessonOpen,
            _ => false
        };
    }

    /// <summary>
    /// The out-of-fuel lesson ends with refilling the jerrycan at the fuel
    /// drum, if the can was left low. The step starts once the generator
    /// is running again and lasts until the can is full.
    /// </summary>
    private bool IsCanRefillPending()
    {
        if (fuelStation == null || jerrycanPourer == null)
            return false;

        if (!canRefillStep &&
            currentLesson == Lesson.OutOfFuel &&
            gameManager.IsGeneratorRunning &&
            jerrycanPourer.Fill01 < canRefillLessonBelow)
        {
            canRefillStep = true;
            Log("Generator running again. Teaching the jerrycan refill.");
        }

        return canRefillStep && !jerrycanPourer.IsFull;
    }

    private bool IsMechanicalFaultActive()
    {
        return mechanicalFault != null &&
               gameManager.IsFaultActive(mechanicalFault.FaultId);
    }

    private void UpdateLessons()
    {
        if (currentLesson == null && !TryStartNextLesson())
            return;

        Lesson lesson = currentLesson.Value;

        if (!lessonProblemFixed && !IsLessonProblemActive(lesson))
        {
            lessonProblemFixed = true;

            Log($"Lesson {lesson}: problem fixed.");
        }

        if (lessonProblemFixed)
        {
            UpdateWrapUp(lesson);
            return;
        }

        switch (lesson)
        {
            case Lesson.LensCleaning:
                UpdateLensLesson();
                break;

            case Lesson.Mechanical:
                UpdateMechanicalLesson();
                break;

            case Lesson.OutOfFuel:
                UpdateFuelLesson();
                break;

            case Lesson.BlownFuse:
                UpdateFuseLesson();
                break;

            case Lesson.GeneratorStall:
                UpdateStallLesson();
                break;

            case Lesson.FogBank:
                UpdateFogLesson();
                break;

            case Lesson.PowerLoad:
                UpdatePowerLesson();
                break;

            case Lesson.BoatGuidance:
                UpdateBoatLesson();
                break;
        }
    }

    private bool TryStartNextLesson()
    {
        while (pendingLessons.Count > 0)
        {
            Lesson next = pendingLessons[0];
            pendingLessons.RemoveAt(0);

            // Fixed without help while it was waiting: nothing to teach.
            if (!IsLessonProblemActive(next))
            {
                taughtLessons.Add(next);

                Log($"Lesson {next} skipped: already fixed by the player.");
                continue;
            }

            currentLesson = next;
            currentLessonName = next.ToString();

            lessonWarningDone = false;
            lessonWarningTimer = 0f;
            lessonWarningLookTimer = 0f;
            lessonProblemFixed = false;

            Log($"Lesson started: {next}.");
            return true;
        }

        return false;
    }

    private void FinishCurrentLesson()
    {
        if (currentLesson == null)
            return;

        taughtLessons.Add(currentLesson.Value);

        // The boat is on its way again: the tutorial's fog lifts.
        if (currentLesson.Value == Lesson.FogBank)
            EndTutorialFog();

        Log($"Lesson finished: {currentLesson.Value}.");

        currentLesson = null;
        currentLessonName = "None";
    }

    /// <summary>
    /// After the problem itself is fixed: if the beacon went dark during
    /// the repair, guide the player back through the key switch and the
    /// radio clearance. Ends immediately when clearance is still valid.
    /// </summary>
    private void UpdateWrapUp(Lesson lesson)
    {
        // The lens is clean: let it turn again.
        if (lesson == Lesson.LensCleaning && lensBeacon.IsBraked)
        {
            AddTarget(lensBrakeLever);
            return;
        }

        bool beaconBlockedByOtherProblem =
            gameManager.IsBeaconOn && !gameManager.IsBeaconPowered;

        if (gameManager.IsBeaconClearanceGranted ||
            beaconBlockedByOtherProblem)
        {
            FinishCurrentLesson();
            return;
        }

        AddBeaconAndRadioTargets();
    }

    /// <summary>
    /// Highlights the warning light until the player has looked at it.
    /// Skipped if the player is already holding the right tool, since
    /// they clearly noticed the problem. Returns true while the warning
    /// light is still being shown.
    /// </summary>
    private bool ShowWarningLight(
        TutorialHighlight warningLight,
        bool playerAlreadyActing)
    {
        if (lessonWarningDone)
            return false;

        if (warningLight == null || playerAlreadyActing)
        {
            lessonWarningDone = true;
            return false;
        }

        AddTarget(warningLight);

        lessonWarningTimer += Time.deltaTime;

        if (IsLookingAt(warningLight.FocusPoint, warningLookAngle))
            lessonWarningLookTimer += Time.deltaTime;

        if (lessonWarningLookTimer >= warningLookDuration ||
            lessonWarningTimer >= warningMaximumDuration)
        {
            lessonWarningDone = true;
        }

        return true;
    }

    private void UpdateLensLesson()
    {
        if (ShowWarningLight(
                fresnelWarningLight,
                IsHeld(cleaningClothGrab)))
        {
            return;
        }

        // The cloth only cleans while the lens stands still. The brake comes
        // before the cloth: it is down here, next to the warning light.
        if (!lensBeacon.IsBraked && lensBeacon.IsTurning)
        {
            AddTarget(lensBrakeLever);
            return;
        }

        if (!IsHeld(cleaningClothGrab))
        {
            AddTarget(cleaningCloth);
            return;
        }

        foreach (KeyValuePair<FresnelDirtSpot, TutorialHighlight> entry
                 in dirtSpotHighlights)
        {
            FresnelDirtSpot spot = entry.Key;

            if (spot != null &&
                spot.gameObject.activeInHierarchy &&
                !spot.IsCleaned)
            {
                AddTarget(entry.Value);
            }
        }
    }

    private void UpdateMechanicalLesson()
    {
        bool wrenchInUse = wrenchController != null &&
                           (wrenchController.IsHeld ||
                            wrenchController.IsLatched);

        if (ShowWarningLight(mechanicalWarningLight, wrenchInUse))
            return;

        if (!wrenchInUse)
        {
            AddTarget(wrench);
            return;
        }

        foreach (KeyValuePair<WrenchRepairPoint, TutorialHighlight> entry
                 in boltHighlights)
        {
            WrenchRepairPoint bolt = entry.Key;

            if (bolt != null &&
                bolt.IsMechanicalFaultActive &&
                !bolt.IsFullyTightened)
            {
                AddTarget(entry.Value);
            }
        }
    }

    private void UpdateFuelLesson()
    {
        GeneratorController.GeneratorState state =
            gameManager.CurrentGeneratorState;

        if (state == GeneratorController.GeneratorState.OutOfFuel)
        {
            if (ShowWarningLight(
                    generatorWarningLight,
                    IsHeld(jerrycanGrab)))
            {
                return;
            }

            AddTarget(IsHeld(jerrycanGrab) ? generatorFiller : jerrycan);
            return;
        }

        // Refuelled already: the warning light has nothing to point at.
        lessonWarningDone = true;

        if (state == GeneratorController.GeneratorState.Off)
        {
            AddTarget(generatorPullCord);
            return;
        }

        // Running again: take the jerrycan to the fuel drum to refill it.
        if (canRefillStep)
        {
            bool canAtDrum = fuelStation != null && fuelStation.HasCan;
            AddTarget(canAtDrum || IsHeld(jerrycanGrab) ? fuelStationHighlight : jerrycan);
        }
    }

    /// <summary>
    /// The engine stalled: the warning lamp, then the pull cord (which
    /// needs a few pulls before the engine catches).
    /// </summary>
    private void UpdateStallLesson()
    {
        if (ShowWarningLight(generatorWarningLight, false))
            return;

        AddTarget(generatorPullCord);
    }

    /// <summary>
    /// A boat is lost in a fog bank: the fog lamp, then the foghorn
    /// button. One blast gets it moving again.
    /// </summary>
    private void UpdateFogLesson()
    {
        if (ShowWarningLight(fogWarningLight, false))
            return;

        AddTarget(foghornButton);
    }

    /// <summary>
    /// The load dial, then the lights lever for as long as the needle is in
    /// the red. Switching off something else, or slowing the beacon, works too.
    /// </summary>
    private void UpdatePowerLesson()
    {
        if (ShowWarningLight(loadGauge, false))
            return;

        TutorialHighlight control = gameManager.AreInteriorLightsPowered
            ? interiorLightsLever
            : beaconSpeedKnob;

        if (powerLoad.IsOverloaded && control != null)
        {
            AddTarget(control);
            return;
        }

        ClosePowerLesson();
    }

    // =========================================================
    // BLOWN FUSE LESSON
    // =========================================================

    private void CreateFuseHighlights()
    {
        // Every fuse in the scene (seated, spare or loose) can be pointed
        // at. Both visuals are outlined; only the active one is visible.
        foreach (Fuse fuse in FindObjectsByType<Fuse>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Renderer[] renderers =
                fuse.GetComponentsInChildren<MeshRenderer>(true);

            fuseHighlights[fuse] = GetOrAddHighlight(
                fuse.gameObject,
                renderers,
                fuse.transform,
                fuseMarkerHeight,
                fuseMarkerSize
            );
        }

        if (fuseBox == null)
            return;

        // Empty slots: marker only, floating just above the clip.
        foreach (XRSocketInteractor socket in fuseBox.SlotSockets)
        {
            slotHighlights[socket] = GetOrAddHighlight(
                socket.gameObject,
                null,
                socket.transform,
                fuseMarkerHeight,
                fuseMarkerSize
            );
        }
    }

    private void UpdateFuseLesson()
    {
        if (fuseBox == null)
        {
            FinishCurrentLesson();
            return;
        }

        bool doorOpen = powerBoxDoorHinge == null ||
                        powerBoxDoorHinge.angle >= powerBoxDoorOpenAngle;

        Fuse heldFuse = GetHeldFuse();

        // Door already open or a fuse in hand: the player is on it.
        if (ShowWarningLight(fuseWarningLight, doorOpen || heldFuse != null))
            return;

        if (!doorOpen)
        {
            AddTarget(powerBoxDoor);
            return;
        }

        // 1. Pull the blown fuse.
        if (fuseBox.TryGetBlownSlot(out XRSocketInteractor _, out Fuse blown))
        {
            AddTarget(GetFuseHighlight(blown));
            return;
        }

        XRSocketInteractor emptySlot = fuseBox.GetEmptySlot();

        if (emptySlot == null)
            return;

        // 3. Holding a good fuse: show where it goes.
        if (heldFuse != null && !heldFuse.IsBlown)
        {
            if (slotHighlights.TryGetValue(emptySlot, out TutorialHighlight slot))
                AddTarget(slot);

            return;
        }

        // 2. Take a good spare (preferably from the door rack).
        Fuse spare = FindSpareFuse();

        if (spare != null)
            AddTarget(GetFuseHighlight(spare));
    }

    private TutorialHighlight GetFuseHighlight(Fuse fuse)
    {
        return fuse != null &&
               fuseHighlights.TryGetValue(fuse, out TutorialHighlight highlight)
            ? highlight
            : null;
    }

    /// <summary>A fuse held in a hand (not one sitting in a socket).</summary>
    private Fuse GetHeldFuse()
    {
        foreach (Fuse fuse in fuseHighlights.Keys)
        {
            if (fuse == null)
                continue;

            XRGrabInteractable grab = fuse.GetComponent<XRGrabInteractable>();

            if (grab != null &&
                grab.isSelected &&
                !(grab.firstInteractorSelecting is XRSocketInteractor))
            {
                return fuse;
            }
        }

        return null;
    }

    /// <summary>
    /// An intact fuse that is not already seated in a circuit slot.
    /// Fuses on the spare rack are preferred over loose ones.
    /// </summary>
    private Fuse FindSpareFuse()
    {
        Fuse loose = null;

        foreach (Fuse fuse in fuseHighlights.Keys)
        {
            if (fuse == null || fuse.IsBlown)
                continue;

            XRGrabInteractable grab = fuse.GetComponent<XRGrabInteractable>();

            if (grab == null)
                continue;

            if (grab.isSelected &&
                fuseBox.IsSlotSocket(grab.firstInteractorSelecting))
            {
                continue;
            }

            if (grab.isSelected &&
                grab.firstInteractorSelecting is XRSocketInteractor)
            {
                return fuse;
            }

            if (loose == null)
                loose = fuse;
        }

        return loose;
    }

    // =========================================================
    // TARGET MANAGEMENT
    // =========================================================

    private void AddTarget(TutorialHighlight highlight)
    {
        if (highlight != null)
            nextTargets.Add(highlight);
    }

    private void ApplyTargets()
    {
        RouteTargetsThroughLadders();

        bool changed = false;

        foreach (TutorialHighlight highlight in activeTargets)
        {
            if (highlight != null && !nextTargets.Contains(highlight))
            {
                highlight.SetHighlighted(false);
                changed = true;
            }
        }

        foreach (TutorialHighlight highlight in nextTargets)
        {
            if (!activeTargets.Contains(highlight))
            {
                highlight.SetHighlighted(true);
                changed = true;
            }
        }

        // Swap the sets instead of allocating new ones each frame.
        HashSet<TutorialHighlight> previous = activeTargets;
        activeTargets = nextTargets;
        nextTargets = previous;

        if (!changed)
            return;

        // Give the player a moment before the first off-screen ping.
        nextPingTime = Time.time + 1.5f;

        currentTargetsInfo = string.Join(
            ", ",
            System.Linq.Enumerable.Select(activeTargets, h => h.name)
        );

        if (activeTargets.Count > 0)
            Log($"Highlighting: {currentTargetsInfo}.");
    }

    private readonly List<TutorialHighlight> routedTargets =
        new List<TutorialHighlight>();

    /// <summary>
    /// Targets inside the tower but on another floor than the player are
    /// swapped for the ladder that leads towards them.
    /// </summary>
    private void RouteTargetsThroughLadders()
    {
        if (towerCenter == null || laddersUp == null || laddersDown == null ||
            floorHeights == null || floorHeights.Length < 2)
            return;

        if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
            cachedCamera = Camera.main;

        if (cachedCamera == null)
            return;

        int playerFloor = FloorOf(cachedCamera.transform.position.y - 0.3f);
        if (playerFloor < 0)
            return;

        routedTargets.Clear();

        foreach (TutorialHighlight highlight in nextTargets)
        {
            int targetFloor = TowerFloorOf(highlight.FocusPoint);

            if (targetFloor < 0 || targetFloor == playerFloor)
            {
                routedTargets.Add(highlight);
                continue;
            }

            bool up = targetFloor > playerFloor;
            TutorialHighlight[] ladders = up ? laddersUp : laddersDown;
            int ladder = up ? playerFloor : playerFloor - 1;

            if (ladder >= 0 && ladder < ladders.Length && ladders[ladder] != null)
                routedTargets.Add(ladders[ladder]);
            else
                routedTargets.Add(highlight);
        }

        nextTargets.Clear();
        foreach (TutorialHighlight highlight in routedTargets)
            nextTargets.Add(highlight);
    }

    /// <summary>Floor index of a point inside the tower, or -1 if outside.</summary>
    private int TowerFloorOf(Vector3 point)
    {
        Vector3 offset = point - towerCenter.position;
        offset.y = 0f;

        if (offset.sqrMagnitude > towerRadius * towerRadius)
            return -1;

        return FloorOf(point.y + 0.05f);
    }

    private int FloorOf(float height)
    {
        if (height < floorHeights[0] - 0.5f)
            return -1;

        int floor = 0;
        for (int i = 1; i < floorHeights.Length; i++)
            if (height >= floorHeights[i])
                floor = i;

        return floor;
    }

    // =========================================================
    // TUTORIAL COMPLETE
    // =========================================================

    /// <summary>True when the intro, the first boat and every fault lesson are done.</summary>
    private bool AreAllLessonsDone()
    {
        if (!introCompleted || currentLesson != null || pendingLessons.Count > 0)
            return false;

        if (scriptFaults)
            return scriptedStep >= ScriptedFaultOrder.Length && !faultsPausedByTutorial;

        return boatToolsIntroduced || taughtLessons.Contains(Lesson.BoatGuidance);
    }

    /// <summary>
    /// Last step: point at the shift chalkboard (it keeps the tally of
    /// the shift) until the player has looked at it, then play the
    /// "tutorial complete" chime.
    /// </summary>
    private void UpdateCompletion()
    {
        if (tutorialCompleted || !AreAllLessonsDone())
            return;

        if (shiftBoard != null)
        {
            AddTarget(shiftBoard);

            boardTimer += Time.deltaTime;

            if (IsLookingAt(shiftBoard.FocusPoint, warningLookAngle))
                boardLookTimer += Time.deltaTime;

            if (boardLookTimer < boardLookDuration &&
                boardTimer < boardMaximumDuration)
            {
                return;
            }
        }

        CompleteTutorial();
    }

    private void CompleteTutorial()
    {
        tutorialCompleted = true;

        if (completeClip == null)
            completeClip = CreateCompleteClip();

        if (completeSource == null)
        {
            // Not placed in the world: it belongs to the player, not an object.
            completeSource = gameObject.AddComponent<AudioSource>();
            completeSource.playOnAwake = false;
            completeSource.spatialBlend = 0f;
        }

        completeSource.PlayOneShot(completeClip, completeVolume);

        Log("Tutorial complete.");

        onTutorialCompleted?.Invoke();
    }

    /// <summary>
    /// The off-screen chime's bell sound, as a rising four-note
    /// arpeggio (C, E, G, high C).
    /// </summary>
    private static AudioClip CreateCompleteClip()
    {
        const int sampleRate = 44100;
        const float noteGap = 0.14f;
        const float duration = 1.8f;

        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };

        int sampleCount = Mathf.CeilToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        for (int n = 0; n < notes.Length; n++)
        {
            int start = Mathf.RoundToInt(n * noteGap * sampleRate);

            // The last note rings a little longer.
            float decayRate = n == notes.Length - 1 ? 3f : 5f;

            for (int i = start; i < sampleCount; i++)
            {
                float t = (float)(i - start) / sampleRate;
                float attack = Mathf.Clamp01(t / 0.01f);
                float decay = Mathf.Exp(-t * decayRate);

                float tone =
                    Mathf.Sin(2f * Mathf.PI * notes[n] * t) * 0.6f +
                    Mathf.Sin(2f * Mathf.PI * notes[n] * 1.5f * t) * 0.25f +
                    Mathf.Sin(2f * Mathf.PI * notes[n] * 2f * t) * 0.1f;

                samples[i] += tone * attack * decay * 0.3f;
            }
        }

        // Fade the very end so the clip never clicks.
        int fade = sampleRate / 20;

        for (int i = 0; i < fade; i++)
            samples[sampleCount - 1 - i] *= (float)i / fade;

        AudioClip clip = AudioClip.Create(
            "TutorialComplete",
            sampleCount,
            1,
            sampleRate,
            false
        );

        clip.SetData(samples, 0);
        return clip;
    }

    // =========================================================
    // OFF-SCREEN SOUND CUE
    // =========================================================

    private void CreatePingSource()
    {
        if (!playOffScreenPing)
            return;

        GameObject pingObject = new GameObject("TutorialPing");
        pingObject.transform.SetParent(transform, false);

        pingSource = pingObject.AddComponent<AudioSource>();
        pingSource.playOnAwake = false;
        pingSource.spatialBlend = 1f;
        pingSource.rolloffMode = AudioRolloffMode.Linear;
        pingSource.minDistance = 1f;
        pingSource.maxDistance = 20f;
        pingSource.dopplerLevel = 0f;

        if (pingClip == null)
            pingClip = CreateChimeClip();
    }

    private void UpdatePing()
    {
        if (pingSource == null ||
            activeTargets.Count == 0 ||
            Time.time < nextPingTime)
        {
            return;
        }

        nextPingTime = Time.time + pingInterval;

        // Only ping when none of the targets is in view. The sound comes
        // from the nearest target (e.g. the binoculars, not the boat
        // marker far out at sea).
        TutorialHighlight pingTarget = null;
        float nearestDistance = float.PositiveInfinity;

        Vector3 listenerPosition = cachedCamera != null
            ? cachedCamera.transform.position
            : transform.position;

        foreach (TutorialHighlight highlight in activeTargets)
        {
            if (highlight == null)
                continue;

            if (IsLookingAt(highlight.FocusPoint, offScreenAngle))
                return;

            float distance =
                (highlight.FocusPoint - listenerPosition).sqrMagnitude;

            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                pingTarget = highlight;
            }
        }

        if (pingTarget == null)
            return;

        pingSource.transform.position = pingTarget.FocusPoint;
        pingSource.PlayOneShot(pingClip, pingVolume);
    }

    private static AudioClip CreateChimeClip()
    {
        const int sampleRate = 44100;
        const float duration = 0.7f;

        int sampleCount = Mathf.CeilToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;

            // Two soft partials with a fast attack and exponential decay.
            float attack = Mathf.Clamp01(t / 0.01f);
            float decay = Mathf.Exp(-t * 6f);

            float tone =
                Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.6f +
                Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.3f;

            samples[i] = tone * attack * decay * 0.5f;
        }

        AudioClip clip = AudioClip.Create(
            "TutorialChime",
            sampleCount,
            1,
            sampleRate,
            false
        );

        clip.SetData(samples, 0);
        return clip;
    }

    // =========================================================
    // HELPERS
    // =========================================================

    private bool IsLookingAt(Vector3 worldPoint, float maximumAngle)
    {
        if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
            cachedCamera = Camera.main;

        if (cachedCamera == null)
            return false;

        Transform view = cachedCamera.transform;
        Vector3 toPoint = worldPoint - view.position;

        if (toPoint.sqrMagnitude < 0.0001f)
            return true;

        return Vector3.Angle(view.forward, toPoint) <= maximumAngle;
    }

    private static bool IsHeld(XRGrabInteractable interactable)
    {
        return interactable != null && interactable.isSelected;
    }

    private void Log(string message)
    {
        if (enableDebugLogs)
            Debug.Log($"[Tutorial] {message}", this);
    }
}
