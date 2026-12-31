
using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class MechanicalFaultController : MonoBehaviour
{
    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    // =========================================================
    // FAULT SETTINGS
    // =========================================================

    [Header("Fault Settings")]
    [SerializeField]
    private string faultId = "BeaconMechanicalFault";

    [Header("Repair Points")]
    [Tooltip("Assign the bolts belonging to this mechanical fault.")]
    [SerializeField]
    private WrenchRepairPoint[] repairPoints =
        Array.Empty<WrenchRepairPoint>();

    [Tooltip("Automatically find child WrenchRepairPoints if the array is empty.")]
    [SerializeField]
    private bool findChildRepairPointsIfEmpty = true;

    [Header("GameManager Integration")]
    [Tooltip("Automatically call LighthouseGameManager.ResolveFault when every bolt is repaired.")]
    [SerializeField]
    private bool resolveGameManagerFaultOnCompletion = true;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information")]
    [SerializeField] private bool isFaultActive;

    [SerializeField] private bool isRepairCompleted;

    [SerializeField] private int totalBoltCount;

    [SerializeField] private int completedBoltCount;

    [SerializeField] private string lastRepairedBolt;

    // =========================================================
    // INTERNAL STATE
    // =========================================================

    private readonly HashSet<WrenchRepairPoint> completedRepairPoints =
        new HashSet<WrenchRepairPoint>();

    private bool hasInitialized;

    // =========================================================
    // PUBLIC PROPERTIES
    // =========================================================

    public string FaultId => faultId;

    public IReadOnlyList<WrenchRepairPoint> RepairPoints
    {
        get
        {
            InitializeRepairPoints();
            return repairPoints;
        }
    }

    public bool IsFaultActive => isFaultActive;

    public bool IsRepairCompleted => isRepairCompleted;

    public int TotalBoltCount => totalBoltCount;

    public int CompletedBoltCount => completedBoltCount;

    public int RemainingBoltCount =>
        Mathf.Max(0, totalBoltCount - completedBoltCount);

    public float RepairProgress =>
        totalBoltCount > 0
            ? (float)completedBoltCount / totalBoltCount
            : 0f;

    // =========================================================
    // EVENTS
    // =========================================================

    public event Action<int, int> RepairProgressChanged;

    public event Action<WrenchRepairPoint> BoltRepaired;

    public event Action FaultRepairCompleted;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Awake()
    {
        InitializeRepairPoints();
    }

    private void OnDestroy()
    {
        UnsubscribeFromRepairPoints();
    }

    private bool InitializeRepairPoints()
    {
        if (hasInitialized)
            return repairPoints != null && repairPoints.Length > 0;

        hasInitialized = true;

        // Discover child repair points if no explicit references
        // have been assigned in the Inspector.
        if ((repairPoints == null || repairPoints.Length == 0) &&
            findChildRepairPointsIfEmpty)
        {
            repairPoints =
                GetComponentsInChildren<WrenchRepairPoint>(true);
        }

        if (repairPoints == null || repairPoints.Length == 0)
        {
            repairPoints = Array.Empty<WrenchRepairPoint>();

            Debug.LogError(
                "[MechanicalFaultController] No WrenchRepairPoints found!",
                this
            );

            return false;
        }

        List<WrenchRepairPoint> validPoints =
            new List<WrenchRepairPoint>();

        HashSet<WrenchRepairPoint> uniquePoints =
            new HashSet<WrenchRepairPoint>();

        foreach (WrenchRepairPoint repairPoint in repairPoints)
        {
            if (repairPoint == null)
            {
                Debug.LogWarning(
                    "[MechanicalFaultController] A repair point reference is missing.",
                    this
                );

                continue;
            }

            // Avoid counting the same bolt more than once.
            if (!uniquePoints.Add(repairPoint))
                continue;

            if (!repairPoint.PrepareForMechanicalFault())
            {
                Debug.LogError(
                    $"[MechanicalFaultController] Could not prepare " +
                    $"'{repairPoint.name}'.",
                    repairPoint
                );

                continue;
            }

            repairPoint.FullyTightened +=
                HandleBoltFullyTightened;

            validPoints.Add(repairPoint);
        }

        repairPoints = validPoints.ToArray();

        totalBoltCount = repairPoints.Length;

        completedBoltCount = 0;

        if (totalBoltCount == 0)
        {
            Debug.LogError(
                "[MechanicalFaultController] No valid repair points remain!",
                this
            );

            return false;
        }

        if (repairPoints.Length != uniquePoints.Count)
        {
            Debug.LogWarning(
                "[MechanicalFaultController] Some repair points " +
                "could not be initialized.",
                this
            );
        }

        if (enableDebugLogs)
            Debug.Log(
                $"[MechanicalFaultController] Initialized '{faultId}' " +
                $"with {totalBoltCount} repair points.",
                this
            );

        return true;
    }

    private void UnsubscribeFromRepairPoints()
    {
        if (repairPoints == null)
            return;

        foreach (WrenchRepairPoint repairPoint in repairPoints)
        {
            if (repairPoint == null)
                continue;

            repairPoint.FullyTightened -=
                HandleBoltFullyTightened;
        }
    }

    // =========================================================
    // FAULT ACTIVATION
    // =========================================================

    /// <summary>
    /// Activates the mechanical fault and loosens every bolt.
    /// Intended to be called by LighthouseFaultDefinition.OnFaultActivated.
    /// </summary>
    public void ActivateFault()
    {
        if (!InitializeRepairPoints())
            return;

        if (isFaultActive)
        {
            Debug.LogWarning(
                "[MechanicalFaultController] Fault is already active.",
                this
            );

            return;
        }

        // Validate every bolt before activating any of them.
        foreach (WrenchRepairPoint repairPoint in repairPoints)
        {
            if (repairPoint == null ||
                !repairPoint.CanActivateMechanicalFault)
            {
                Debug.LogWarning(
                    "[MechanicalFaultController] Cannot activate the fault " +
                    "right now (a bolt is occupied or unavailable). " +
                    "Cancelling it so it can be rescheduled.",
                    this
                );

                CancelGameManagerFault();
                return;
            }
        }

        completedRepairPoints.Clear();

        completedBoltCount = 0;

        lastRepairedBolt = "";

        isRepairCompleted = false;

        isFaultActive = true;

        // Activate all bolts.
        foreach (WrenchRepairPoint repairPoint in repairPoints)
        {
            if (!repairPoint.ActivateMechanicalFault())
            {
                Debug.LogError(
                    $"[MechanicalFaultController] Failed to activate " +
                    $"bolt '{repairPoint.name}'.",
                    repairPoint
                );

                isFaultActive = false;

                CancelGameManagerFault();
                return;
            }
        }

        RepairProgressChanged?.Invoke(
            completedBoltCount,
            totalBoltCount
        );

        if (enableDebugLogs)
            Debug.Log(
                $"[MechanicalFaultController] Mechanical fault activated. " +
                $"All {totalBoltCount} bolts are now loosened.",
                this
            );
    }

    /// <summary>
    /// The GameManager marks a fault active before asking us to activate
    /// it. If we can't, resolve it there too, otherwise it would stay
    /// active with nothing to repair.
    /// </summary>
    private void CancelGameManagerFault()
    {
        LighthouseGameManager gameManager = LighthouseGameManager.Instance;

        if (gameManager != null && gameManager.IsFaultActive(faultId))
            gameManager.ResolveFault(faultId);
    }

    // =========================================================
    // INDIVIDUAL BOLT COMPLETION
    // =========================================================

    private void HandleBoltFullyTightened(
        WrenchRepairPoint repairedPoint)
    {
        if (!isFaultActive || repairedPoint == null)
            return;

        // Prevent duplicate completion notifications.
        if (!completedRepairPoints.Add(repairedPoint))
            return;

        completedBoltCount++;

        lastRepairedBolt = repairedPoint.name;

        if (enableDebugLogs)
            Debug.Log(
                $"[MechanicalFaultController] Bolt repaired: " +
                $"{repairedPoint.name}. " +
                $"Progress: {completedBoltCount}/{totalBoltCount}.",
                this
            );

        BoltRepaired?.Invoke(repairedPoint);

        RepairProgressChanged?.Invoke(
            completedBoltCount,
            totalBoltCount
        );

        if (completedBoltCount >= totalBoltCount)
        {
            CompleteFaultRepair();
        }
    }

    // =========================================================
    // OVERALL REPAIR COMPLETION
    // =========================================================

    private void CompleteFaultRepair()
    {
        if (!isFaultActive)
            return;

        isFaultActive = false;

        isRepairCompleted = true;

        if (enableDebugLogs)
            Debug.Log(
                $"[MechanicalFaultController] All {totalBoltCount} bolts " +
                $"have been repaired. Mechanical fault resolved.",
                this
            );

        FaultRepairCompleted?.Invoke();

        // Resolve the corresponding entry in LighthouseGameManager.
        if (!resolveGameManagerFaultOnCompletion)
            return;

        if (LighthouseGameManager.Instance == null)
        {
            Debug.LogWarning(
                "[MechanicalFaultController] LighthouseGameManager " +
                "instance is missing. The physical repair completed, " +
                "but the registered fault could not be resolved.",
                this
            );

            return;
        }

        bool resolved =
            LighthouseGameManager.Instance.ResolveFault(faultId);

        if (!resolved)
        {
            Debug.LogWarning(
                $"[MechanicalFaultController] Could not resolve " +
                $"GameManager fault '{faultId}'. " +
                "Check that the fault exists and is active.",
                this
            );
        }
    }
}
