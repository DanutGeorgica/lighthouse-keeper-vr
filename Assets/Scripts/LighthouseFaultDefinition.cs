
using System;
using UnityEngine;
using UnityEngine.Events;

public enum LighthouseFaultSpawnMode
{
    CustomEvent,
    FresnelDirtSpot
}

[Serializable]
public class LighthouseFaultDefinition
{
    [Header("Identification")]
    [SerializeField] private string faultId = "NewFault";

    [SerializeField] private bool isEnabled = true;

    [Header("Scheduling")]
    [SerializeField] private bool spawnAutomatically = true;

    [SerializeField] private bool startsActive = false;

    [SerializeField, Min(1f)]
    private float minimumInterval = 180f;

    [SerializeField, Min(1f)]
    private float maximumInterval = 300f;

    [Header("Beacon Effects")]
    [Tooltip("When active, this fault makes the lighthouse beacon unavailable.")]
    [SerializeField] private bool affectsBeacon;

    [Header("Fault Spawning")]
    [SerializeField]
    private LighthouseFaultSpawnMode spawnMode =
        LighthouseFaultSpawnMode.CustomEvent;

    [Tooltip("Invoked when the fault becomes active.")]
    [SerializeField]
    private UnityEvent onFaultActivated =
        new UnityEvent();

    [Tooltip("Invoked when the fault is resolved.")]
    [SerializeField]
    private UnityEvent onFaultResolved =
        new UnityEvent();

    // Runtime state. These values are not saved into the scene.

    [NonSerialized] private bool isActive;

    [NonSerialized] private float nextSpawnTime;

    public string FaultId => faultId;

    public bool IsEnabled => isEnabled;

    public bool SpawnAutomatically => spawnAutomatically;

    public bool StartsActive => startsActive;

    public float MinimumInterval => Mathf.Max(1f, minimumInterval);

    public float MaximumInterval =>
        Mathf.Max(MinimumInterval, maximumInterval);

    public bool AffectsBeacon => affectsBeacon;

    public LighthouseFaultSpawnMode SpawnMode => spawnMode;

    public bool IsActive => isActive;

    public float NextSpawnTime
    {
        get => nextSpawnTime;
        set => nextSpawnTime = value;
    }

    public void SetActive(bool active)
    {
        isActive = active;
    }

    public void InvokeActivated()
    {
        onFaultActivated?.Invoke();
    }

    public void InvokeResolved()
    {
        onFaultResolved?.Invoke();
    }
}
