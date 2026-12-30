using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// The fuel drum next to the generator. Stand the jerrycan on the drip
/// tray (a socket) and the tap fills it over a few seconds. The drum
/// never runs out.
///
/// Wiring: the can socket's Select Entered / Select Exited events call
/// OnCanDocked / OnCanRemoved. This component is also the socket's hover
/// and select filter, so only the jerrycan snaps onto the tray.
/// </summary>
[DisallowMultipleComponent]
public class FuelStation : MonoBehaviour, IXRHoverFilter, IXRSelectFilter
{
    [Header("References")]
    [SerializeField] private XRSocketInteractor canSocket;

    [Tooltip("Stream of fuel from the tap. Plays while filling.")]
    [SerializeField] private ParticleSystem tapStream;

    [Tooltip("The gauge needle's pivot. Rotates with the can's fill level.")]
    [SerializeField] private Transform gaugeNeedle;

    [Tooltip("The tap handle. Turns open while filling.")]
    [SerializeField] private Transform tapHandle;

    [Header("Filling")]
    [Tooltip("Seconds to fill an empty jerrycan.")]
    [SerializeField, Min(0.1f)] private float fillDuration = 4f;

    [Header("Gauge")]
    [Tooltip("Local axis the needle turns around (out of the dial face).")]
    [SerializeField] private Vector3 needleAxis = Vector3.forward;

    [SerializeField] private float emptyAngle = -95f;
    [SerializeField] private float fullAngle = 95f;
    [SerializeField, Min(0f)] private float needleSpeed = 4f;

    [Header("Tap Handle")]
    [SerializeField] private Vector3 tapHandleAxis = Vector3.forward;
    [SerializeField] private float tapOpenAngle = 70f;

    [Header("Sound")]
    [Tooltip("Optional. A soft pouring sound is generated if empty.")]
    [SerializeField] private AudioClip fillClip;
    [SerializeField, Range(0f, 1f)] private float fillVolume = 0.35f;

    [Header("Events")]
    public UnityEvent onCanDocked;
    public UnityEvent onFillStarted;
    public UnityEvent onCanFull;
    public UnityEvent onCanRemoved;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private JerrycanFuelPourer dockedCan;
    [SerializeField] private bool isFilling;

    private AudioSource audioSource;
    private Quaternion needleRest;
    private Quaternion tapRest;
    private float needleFill;
    private float tapOpen;

    public bool HasCan => dockedCan != null;
    public bool IsFilling => isFilling;
    public XRSocketInteractor CanSocket => canSocket;

    public bool canProcess => isActiveAndEnabled;

    // =========================================================
    // UNITY CALLBACKS
    // =========================================================

    private void Awake()
    {
        if (gaugeNeedle != null)
            needleRest = gaugeNeedle.localRotation;

        if (tapHandle != null)
            tapRest = tapHandle.localRotation;

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = true;
        audioSource.spatialBlend = 1f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.minDistance = 1f;
        audioSource.maxDistance = 12f;
        audioSource.volume = fillVolume;
        audioSource.clip = fillClip != null ? fillClip : CreatePourClip();

        if (tapStream != null)
            tapStream.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ApplyNeedle();
    }

    private void Update()
    {
        bool shouldFill = dockedCan != null && !dockedCan.IsFull;

        if (shouldFill)
        {
            float rate = dockedCan.Capacity / fillDuration;
            dockedCan.Refill(rate * Time.deltaTime);
        }

        SetFilling(shouldFill);

        if (isFilling && dockedCan != null && dockedCan.IsFull)
        {
            SetFilling(false);
            Log("Jerrycan full.");
            onCanFull?.Invoke();
        }

        float targetFill = dockedCan != null ? dockedCan.Fill01 : 0f;
        needleFill = Mathf.MoveTowards(needleFill, targetFill,
                                       needleSpeed * Time.deltaTime);

        tapOpen = Mathf.MoveTowards(tapOpen, isFilling ? 1f : 0f,
                                    6f * Time.deltaTime);
        ApplyNeedle();
    }

    private void OnDisable()
    {
        SetFilling(false);
    }

    // =========================================================
    // SOCKET EVENTS (wired in the inspector)
    // =========================================================

    public void OnCanDocked(SelectEnterEventArgs args)
    {
        JerrycanFuelPourer can = GetCan(args?.interactableObject);

        if (can == null)
            return;

        dockedCan = can;
        Log($"Jerrycan docked ({can.RemainingFuel:F1} / {can.Capacity:F0} L).");
        onCanDocked?.Invoke();
    }

    public void OnCanRemoved(SelectExitEventArgs args)
    {
        if (dockedCan == null)
            return;

        dockedCan = null;
        SetFilling(false);
        Log("Jerrycan removed.");
        onCanRemoved?.Invoke();
    }

    // =========================================================
    // FILTER: only the jerrycan fits on the tray
    // =========================================================

    public bool Process(IXRHoverInteractor interactor, UnityEngine.XR.Interaction.Toolkit.Interactables.IXRHoverInteractable interactable)
    {
        return GetCan(interactable) != null;
    }

    public bool Process(IXRSelectInteractor interactor, UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable interactable)
    {
        return GetCan(interactable) != null;
    }

    private static JerrycanFuelPourer GetCan(object interactable)
    {
        return interactable is Component component
            ? component.GetComponent<JerrycanFuelPourer>()
            : null;
    }

    // =========================================================
    // VISUALS
    // =========================================================

    private void SetFilling(bool filling)
    {
        if (isFilling == filling)
            return;

        isFilling = filling;

        if (filling)
        {
            if (tapStream != null)
                tapStream.Play();

            if (audioSource.clip != null)
                audioSource.Play();

            Log("Filling the jerrycan.");
            onFillStarted?.Invoke();
        }
        else
        {
            if (tapStream != null)
                tapStream.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            audioSource.Stop();
        }
    }

    private void ApplyNeedle()
    {
        Vector3 axis = needleAxis.sqrMagnitude > 0.0001f ? needleAxis.normalized : Vector3.forward;

        if (gaugeNeedle != null)
        {
            float angle = Mathf.Lerp(emptyAngle, fullAngle, needleFill);
            gaugeNeedle.localRotation = needleRest * Quaternion.AngleAxis(angle, axis);
        }

        if (tapHandle != null)
        {
            Vector3 tapAxis = tapHandleAxis.sqrMagnitude > 0.0001f ? tapHandleAxis.normalized : Vector3.forward;
            tapHandle.localRotation = tapRest * Quaternion.AngleAxis(tapOpen * tapOpenAngle, tapAxis);
        }
    }

    /// <summary>A soft, looping liquid hiss with a slow gurgle.</summary>
    private static AudioClip CreatePourClip()
    {
        const int sampleRate = 22050;
        const float seconds = 2f;
        int count = (int)(sampleRate * seconds);
        float[] samples = new float[count];
        System.Random random = new System.Random(7);
        float low = 0f;
        float band = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)sampleRate;
            float noise = (float)(random.NextDouble() * 2.0 - 1.0);
            low += (noise - low) * 0.12f;
            band += (low - band) * 0.5f;
            float gurgle = 0.6f + 0.4f * Mathf.Sin(t * Mathf.PI * 2f * 3f) *
                           Mathf.Sin(t * Mathf.PI * 2f * 0.5f);
            samples[i] = (low - band * 0.6f) * gurgle * 1.6f;
        }

        // Cross-fade the ends so the loop has no click.
        int fade = sampleRate / 20;
        for (int i = 0; i < fade; i++)
        {
            float k = i / (float)fade;
            samples[i] = samples[i] * k + samples[count - fade + i] * (1f - k);
        }

        AudioClip clip = AudioClip.Create("FuelPour", count - fade, 1, sampleRate, false);
        float[] trimmed = new float[count - fade];
        System.Array.Copy(samples, trimmed, count - fade);
        clip.SetData(trimmed, 0);
        return clip;
    }

    private void Log(string message)
    {
        if (enableDebugLogs)
            Debug.Log("[FuelStation] " + message, this);
    }
}
