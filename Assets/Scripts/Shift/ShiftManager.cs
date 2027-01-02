
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A shift = a fixed number of boats.
///
/// - Every boat that spawns counts toward the shift. Once the last one has
///   spawned, no more boats come.
/// - A boat that reaches its exit is "guided", one that sinks is "lost".
/// - The shift is complete when every boat is guided or lost, and failed
///   as soon as too many boats are lost (if a limit is set).
/// - Faults get more frequent as the shift goes on (difficulty curve).
/// - Progress and the end-of-shift report are shown on an LED display.
///   A button (wired to StartNextShift) begins the next shift; the
///   tutorial only ever runs in the first shift.
/// </summary>
[DisallowMultipleComponent]
public class ShiftManager : MonoBehaviour
{
    public enum ShiftState
    {
        Running,
        Complete,
        Failed
    }

    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    [SerializeField] private LighthouseGameManager gameManager;

    [SerializeField] private BoatSpawner spawner;

    [SerializeField] private GeneratorController generator;

    [Tooltip("Chalkboard showing progress during the shift and the report after it.")]
    [SerializeField] private ShiftBoard board;

    [Tooltip("Optional. Fog banks get more likely as the shift goes on; " +
             "each new shift starts clear.")]
    [SerializeField] private WeatherSystem weather;

    // =========================================================
    // SHIFT RULES
    // =========================================================

    [Header("Shift Rules")]
    [SerializeField, Min(1)] private int boatsPerShift = 8;

    [Tooltip("The shift fails once this many boats are lost. 0 = never fails.")]
    [SerializeField, Min(0)] private int maxLostBoats = 3;

    [Header("Rating")]
    [Tooltip("At most this many lost boats for 3 stars.")]
    [SerializeField, Min(0)] private int threeStarMaxLost = 0;

    [Tooltip("At most this many lost boats for 2 stars (otherwise 1 star).")]
    [SerializeField, Min(0)] private int twoStarMaxLost = 1;

    // =========================================================
    // DIFFICULTY
    // =========================================================

    [Header("Difficulty")]
    [Tooltip(
        "Fault intervals are multiplied by this at the start of a shift " +
        "(higher = calmer)."
    )]
    [SerializeField, Min(0.01f)] private float startIntervalMultiplier = 1.5f;

    [Tooltip("...and by this by the last boat (lower = busier).")]
    [SerializeField, Min(0.01f)] private float endIntervalMultiplier = 0.6f;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private int shiftNumber = 1;

    [SerializeField] private ShiftState state = ShiftState.Running;

    [SerializeField] private int boatsSpawned;

    [SerializeField] private int boatsGuided;

    [SerializeField] private int boatsLost;

    [SerializeField] private int faultsFixed;

    [SerializeField] private float beaconDarkSeconds;

    [Tooltip("Boats guided / lost in the shifts before this one.")]
    [SerializeField] private int earlierShiftsGuided;

    [SerializeField] private int earlierShiftsLost;

    [Tooltip("Finished shifts from earlier sessions (saved).")]
    [SerializeField] private int earlierSessionShifts;

    [Tooltip("Best star rating of any finished shift (-1 = none yet).")]
    [SerializeField] private int bestStars = -1;

    private readonly HashSet<GameObject> exitedBoats = new HashSet<GameObject>();

    private bool beaconLitThisShift;

    private bool ignoreRemovals;

    private bool generatorWasOutOfFuel;

    // Faults that really happened. A fault cancelled straight away (e.g.
    // the bolts were busy, or the generator wasn't running to stall) is
    // resolved before it is announced, so it never lands here and isn't
    // counted as fixed.
    private readonly HashSet<string> activeFaults = new HashSet<string>();

    private bool faultsPausedByShift;

    // One entry per boat of the shift, in spawn order.
    private readonly List<ShiftBoard.BoatResult> boatResults =
        new List<ShiftBoard.BoatResult>();

    private readonly Dictionary<GameObject, int> boatIndices =
        new Dictionary<GameObject, int>();

    private bool boardDirty = true;

    public int ShiftNumber => shiftNumber;

    public ShiftState State => state;

    public int BoatsPerShift => boatsPerShift;

    public int BoatsGuided => boatsGuided;

    public int BoatsLost => boatsLost;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Start()
    {
        if (gameManager == null)
            gameManager = LighthouseGameManager.Instance;

        if (spawner == null)
            spawner = FindFirstObjectByType<BoatSpawner>();

        if (generator == null)
            generator = FindFirstObjectByType<GeneratorController>();

        if (gameManager == null || spawner == null)
        {
            Debug.LogError("[ShiftManager] Game manager or boat spawner missing.", this);
            enabled = false;
            return;
        }

        spawner.BoatSpawned += HandleBoatSpawned;
        spawner.BoatDespawnRequested += HandleBoatExited;
        spawner.BoatRemoved += HandleBoatRemoved;
        gameManager.FaultActivated += HandleFaultActivated;
        gameManager.FaultResolved += HandleFaultResolved;

        if (generator != null)
            generator.StateChanged += HandleGeneratorStateChanged;

        ShiftBoard.Record saved = PlayerSettings.LoadRecord();
        earlierSessionShifts = saved.ShiftsPlayed;
        earlierShiftsGuided = saved.Guided;
        earlierShiftsLost = saved.Lost;
        bestStars = saved.BestStars;

        ResetBoatResults();

        // The first boat may already have spawned before this Start ran.
        for (int i = 0; i < spawner.ActiveBoatCount; i++)
            RegisterBoat(spawner.GetActiveBoat(i));

        CheckSpawnLimit();

        ApplyDifficulty();
        boardDirty = true;
    }

    private void ResetBoatResults()
    {
        boatResults.Clear();
        boatIndices.Clear();

        for (int i = 0; i < boatsPerShift; i++)
            boatResults.Add(ShiftBoard.BoatResult.Pending);
    }

    private void RegisterBoat(GameObject boat)
    {
        if (boat == null || boatIndices.ContainsKey(boat))
            return;

        boatIndices[boat] = boatsSpawned;
        boatsSpawned++;
    }

    private void SetBoatResult(GameObject boat, ShiftBoard.BoatResult result)
    {
        if (boat != null &&
            boatIndices.TryGetValue(boat, out int index) &&
            index >= 0 && index < boatResults.Count)
        {
            boatResults[index] = result;
        }

        boardDirty = true;
    }

    private void OnDestroy()
    {
        if (spawner != null)
        {
            spawner.BoatSpawned -= HandleBoatSpawned;
            spawner.BoatDespawnRequested -= HandleBoatExited;
            spawner.BoatRemoved -= HandleBoatRemoved;
        }

        if (gameManager != null)
        {
            gameManager.FaultActivated -= HandleFaultActivated;
            gameManager.FaultResolved -= HandleFaultResolved;
        }

        if (generator != null)
            generator.StateChanged -= HandleGeneratorStateChanged;
    }

    // =========================================================
    // UPDATE
    // =========================================================

    private void Update()
    {
        if (state == ShiftState.Running)
        {
            // Count beacon darkness only once it has been lit this shift,
            // so the first shift's intro doesn't count against the player.
            if (gameManager.IsBeaconPowered)
                beaconLitThisShift = true;
            else if (beaconLitThisShift)
                beaconDarkSeconds += Time.deltaTime;
        }

        if (boardDirty)
            UpdateBoard();
    }

    // =========================================================
    // BOAT EVENTS
    // =========================================================

    private void HandleBoatSpawned(GameObject boat)
    {
        if (state != ShiftState.Running)
            return;

        RegisterBoat(boat);
        CheckSpawnLimit();

        Log($"Boat {boatsSpawned}/{boatsPerShift} of shift {shiftNumber} spawned.");
    }

    private void CheckSpawnLimit()
    {
        // The last boat of the shift is out: no more after it.
        if (boatsSpawned >= boatsPerShift)
            spawner.SpawningStopped = true;
    }

    private void HandleBoatExited(GameObject boat, Transform waypoint)
    {
        if (state != ShiftState.Running || boat == null)
            return;

        exitedBoats.Add(boat);
        boatsGuided++;
        SetBoatResult(boat, ShiftBoard.BoatResult.Guided);

        Log($"Boat guided ({boatsGuided} guided, {boatsLost} lost).");

        ApplyDifficulty();
        CheckShiftEnd();
    }

    private void HandleBoatRemoved(GameObject boat)
    {
        if (boat == null || ignoreRemovals)
            return;

        // Removed without reaching its exit: it sank.
        if (exitedBoats.Remove(boat) || state != ShiftState.Running)
            return;

        boatsLost++;
        SetBoatResult(boat, ShiftBoard.BoatResult.Lost);

        Log($"Boat lost ({boatsGuided} guided, {boatsLost} lost).");

        ApplyDifficulty();
        CheckShiftEnd();
    }

    // =========================================================
    // OTHER STATISTICS
    // =========================================================

    private void HandleFaultActivated(string faultId)
    {
        if (gameManager.IsFaultActive(faultId))
            activeFaults.Add(faultId);
    }

    private void HandleFaultResolved(string faultId)
    {
        if (!activeFaults.Remove(faultId))
            return;

        if (state == ShiftState.Running)
            faultsFixed++;
    }

    private void HandleGeneratorStateChanged(GeneratorController.GeneratorState newState)
    {
        if (newState == GeneratorController.GeneratorState.OutOfFuel)
        {
            generatorWasOutOfFuel = true;
        }
        else if (newState == GeneratorController.GeneratorState.Running &&
                 generatorWasOutOfFuel)
        {
            generatorWasOutOfFuel = false;

            if (state == ShiftState.Running)
                faultsFixed++;
        }
    }

    // =========================================================
    // SHIFT FLOW
    // =========================================================

    private void ApplyDifficulty()
    {
        float progress = Mathf.Clamp01(
            (boatsGuided + boatsLost) / (float)Mathf.Max(1, boatsPerShift)
        );

        gameManager.FaultIntervalMultiplier = Mathf.Lerp(
            startIntervalMultiplier,
            endIntervalMultiplier,
            progress
        );

        if (weather != null)
            weather.Intensity = progress;
    }

    private void CheckShiftEnd()
    {
        if (state != ShiftState.Running)
            return;

        if (maxLostBoats > 0 && boatsLost >= maxLostBoats)
            EndShift(ShiftState.Failed);
        else if (boatsGuided + boatsLost >= boatsPerShift)
            EndShift(ShiftState.Complete);
    }

    private void EndShift(ShiftState result)
    {
        state = result;
        bestStars = Mathf.Max(bestStars, GetStars());
        PlayerSettings.SaveRecord(BuildRecord());

        spawner.SpawningStopped = true;

        // A failed shift ends right away: clear the remaining boats.
        if (result == ShiftState.Failed)
        {
            ignoreRemovals = true;
            spawner.DespawnAllBoats();
            ignoreRemovals = false;
        }

        // A quiet lighthouse while the report is up.
        if (!gameManager.AutomaticFaultsPaused)
        {
            gameManager.AutomaticFaultsPaused = true;
            faultsPausedByShift = true;
        }

        boardDirty = true;

        Log(
            $"Shift {shiftNumber} {(result == ShiftState.Complete ? "COMPLETE" : "FAILED")}. " +
            $"Guided {boatsGuided}, lost {boatsLost}, faults fixed {faultsFixed}, " +
            $"beacon dark {FormatTime(beaconDarkSeconds)}, rating {GetStars()} star(s)."
        );
    }

    /// <summary>
    /// Starts the next shift. Wire a button's event to this. Does nothing
    /// while a shift is still running.
    /// </summary>
    public void StartNextShift()
    {
        if (state == ShiftState.Running)
            return;

        earlierShiftsGuided += boatsGuided;
        earlierShiftsLost += boatsLost;

        shiftNumber++;
        state = ShiftState.Running;

        boatsSpawned = 0;
        boatsGuided = 0;
        boatsLost = 0;
        faultsFixed = 0;
        beaconDarkSeconds = 0f;
        beaconLitThisShift = gameManager.IsBeaconPowered;
        exitedBoats.Clear();
        ResetBoatResults();

        ApplyDifficulty();

        if (weather != null)
            weather.ResetToClear();

        // Faults come back with fresh timers.
        if (faultsPausedByShift)
        {
            faultsPausedByShift = false;
            gameManager.AutomaticFaultsPaused = false;
        }

        ignoreRemovals = true;
        spawner.DespawnAllBoats();
        ignoreRemovals = false;

        spawner.SpawningStopped = false;
        spawner.SpawnNow();

        boardDirty = true;

        Log($"Shift {shiftNumber} started.");
    }

    // =========================================================
    // RATING
    // =========================================================

    public int GetStars()
    {
        if (state == ShiftState.Failed)
            return 0;

        if (boatsLost <= threeStarMaxLost)
            return 3;

        return boatsLost <= twoStarMaxLost ? 2 : 1;
    }

    // =========================================================
    // DISPLAY
    // =========================================================

    private void UpdateBoard()
    {
        boardDirty = false;

        if (board == null)
            return;

        // Keep the tally the same length as the shift (it can be changed
        // in the inspector).
        while (boatResults.Count < boatsPerShift)
            boatResults.Add(ShiftBoard.BoatResult.Pending);

        while (boatResults.Count > boatsPerShift)
            boatResults.RemoveAt(boatResults.Count - 1);

        ShiftBoard.Record record = BuildRecord();

        if (state == ShiftState.Running)
        {
            board.ShowProgress(shiftNumber, boatResults, boatsLost, maxLostBoats, record);
            return;
        }

        board.ShowReport(
            shiftNumber,
            state == ShiftState.Failed,
            GetStars(),
            boatResults,
            boatsGuided,
            boatsLost,
            faultsFixed,
            FormatTime(beaconDarkSeconds),
            record
        );
    }

    private ShiftBoard.Record BuildRecord()
    {
        return new ShiftBoard.Record
        {
            ShiftsPlayed = earlierSessionShifts + shiftNumber,
            Guided = earlierShiftsGuided + boatsGuided,
            Lost = earlierShiftsLost + boatsLost,
            BestStars = bestStars
        };
    }

    private static string FormatTime(float seconds)
    {
        int total = Mathf.FloorToInt(seconds);
        return $"{total / 60}:{total % 60:00}";
    }

    private void Log(string message)
    {
        if (enableDebugLogs)
            Debug.Log($"[ShiftManager] {message}", this);
    }
}
