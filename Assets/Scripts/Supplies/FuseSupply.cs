using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// A small wooden box of spare fuses. The rack at the back holds good
/// fuses upright; a new one appears in an empty slot after a short delay,
/// so the supply never runs out. The open bin at the front takes old
/// fuses: anything with a Fuse component let go of inside the bin is
/// removed.
///
/// Wiring: each slot socket's Select Exited event calls OnFuseTaken, and
/// this component is each slot's hover and select filter (only intact
/// fuses go back on the rack). The bin is the trigger collider on this
/// object.
/// </summary>
[DisallowMultipleComponent]
public class FuseSupply : MonoBehaviour, IXRHoverFilter, IXRSelectFilter
{
    [Header("Rack")]
    [Tooltip("The fuse prefab (Prefabs/Interactables/fuse).")]
    [SerializeField] private Fuse fusePrefab;

    [SerializeField] private XRSocketInteractor[] slots = new XRSocketInteractor[0];

    [Tooltip("Seconds a slot stays empty before a new fuse appears.")]
    [SerializeField, Min(0f)] private float refillDelay = 2f;

    [Tooltip("New fuses are parented here to keep the hierarchy tidy.")]
    [SerializeField] private Transform spawnedFuseParent;

    [Header("Bin")]
    [Tooltip("Seconds a let-go fuse sits in the bin before it disappears.")]
    [SerializeField, Min(0f)] private float binDelay = 0.6f;

    [Tooltip("Optional. A soft wooden knock is generated if empty.")]
    [SerializeField] private AudioClip binClip;
    [SerializeField, Range(0f, 1f)] private float binVolume = 0.6f;

    [Header("Events")]
    public UnityEvent onFuseTaken;
    public UnityEvent onFuseBinned;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    private float[] emptySince;
    private readonly Dictionary<Fuse, float> fusesInBin = new Dictionary<Fuse, float>();
    private readonly List<Fuse> toRemove = new List<Fuse>();
    private AudioSource audioSource;
    private int spawnedCount;

    // =========================================================
    // UNITY CALLBACKS
    // =========================================================

    private void Awake()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.minDistance = 0.5f;
        audioSource.maxDistance = 8f;

        if (binClip == null)
            binClip = CreateKnockClip();

        emptySince = new float[slots.Length];
        for (int i = 0; i < emptySince.Length; i++)
            emptySince[i] = -1f;
    }

    private void Start()
    {
        // Fill the rack straight away.
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null && !slots[i].hasSelection)
                SpawnInto(slots[i]);
        }
    }

    private void Update()
    {
        UpdateRack();
        UpdateBin();
    }

    // =========================================================
    // RACK
    // =========================================================

    /// <summary>Wired to each slot socket's Select Exited event.</summary>
    public void OnFuseTaken(SelectExitEventArgs args)
    {
        if (args != null && args.isCanceled)
            return;

        onFuseTaken?.Invoke();
    }

    private void UpdateRack()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            XRSocketInteractor slot = slots[i];

            if (slot == null)
                continue;

            if (slot.hasSelection)
            {
                emptySince[i] = -1f;
                continue;
            }

            if (emptySince[i] < 0f)
            {
                emptySince[i] = Time.time;
                continue;
            }

            // Wait while something (a hand, a fuse) is still hovering the slot.
            if (slot.hasHover)
            {
                emptySince[i] = Time.time;
                continue;
            }

            if (Time.time - emptySince[i] >= refillDelay)
            {
                SpawnInto(slot);
                emptySince[i] = -1f;
            }
        }
    }

    private void SpawnInto(XRSocketInteractor slot)
    {
        if (fusePrefab == null || slot.interactionManager == null)
            return;

        Transform attach = slot.attachTransform != null ? slot.attachTransform : slot.transform;
        Fuse fuse = Instantiate(fusePrefab, attach.position, attach.rotation, spawnedFuseParent);
        fuse.name = "Fuse (Supply " + (++spawnedCount) + ")";
        fuse.SetBlown(false);

        XRGrabInteractable grab = fuse.GetComponent<XRGrabInteractable>();

        if (grab != null)
            slot.interactionManager.SelectEnter((IXRSelectInteractor)slot, (IXRSelectInteractable)grab);

        Log("New spare fuse in " + slot.name + ".");
    }

    // =========================================================
    // FILTER: only intact fuses fit the rack
    // =========================================================

    public bool canProcess => isActiveAndEnabled;

    public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable)
    {
        return IsIntactFuse(interactable);
    }

    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
    {
        return IsIntactFuse(interactable);
    }

    private static bool IsIntactFuse(object interactable)
    {
        Fuse fuse = interactable is Component component ? component.GetComponent<Fuse>() : null;
        return fuse != null && !fuse.IsBlown;
    }

    // =========================================================
    // BIN
    // =========================================================

    private void OnTriggerEnter(Collider other)
    {
        Fuse fuse = other.GetComponentInParent<Fuse>();

        if (fuse != null && !fusesInBin.ContainsKey(fuse))
            fusesInBin.Add(fuse, -1f);
    }

    private void OnTriggerExit(Collider other)
    {
        Fuse fuse = other.GetComponentInParent<Fuse>();

        if (fuse != null)
            fusesInBin.Remove(fuse);
    }

    private void UpdateBin()
    {
        if (fusesInBin.Count == 0)
            return;

        toRemove.Clear();
        List<Fuse> keys = new List<Fuse>(fusesInBin.Keys);

        foreach (Fuse fuse in keys)
        {
            if (fuse == null)
            {
                toRemove.Add(fuse);
                continue;
            }

            XRGrabInteractable grab = fuse.GetComponent<XRGrabInteractable>();

            // Still in a hand (or a socket): wait for the player to let go.
            if (grab != null && grab.isSelected)
            {
                fusesInBin[fuse] = -1f;
                continue;
            }

            if (fusesInBin[fuse] < 0f)
            {
                fusesInBin[fuse] = Time.time;
                continue;
            }

            if (Time.time - fusesInBin[fuse] >= binDelay)
            {
                toRemove.Add(fuse);
                Log("Binned " + fuse.name + (fuse.IsBlown ? " (blown)." : "."));
                Destroy(fuse.gameObject);

                if (binClip != null)
                    audioSource.PlayOneShot(binClip, binVolume);

                onFuseBinned?.Invoke();
            }
        }

        foreach (Fuse fuse in toRemove)
            fusesInBin.Remove(fuse);
    }

    /// <summary>A short, dull wooden knock.</summary>
    private static AudioClip CreateKnockClip()
    {
        const int sampleRate = 22050;
        int count = sampleRate / 5;
        float[] samples = new float[count];
        System.Random random = new System.Random(3);

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)sampleRate;
            float noise = (float)(random.NextDouble() * 2.0 - 1.0);
            float body = Mathf.Sin(t * Mathf.PI * 2f * 180f) * Mathf.Exp(-t * 30f);
            float click = noise * Mathf.Exp(-t * 120f);
            samples[i] = (body * 0.8f + click * 0.4f) * 0.8f;
        }

        AudioClip clip = AudioClip.Create("FuseBinKnock", count, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void Log(string message)
    {
        if (enableDebugLogs)
            Debug.Log("[FuseSupply] " + message, this);
    }
}
