
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// The power box's fuse board.
///
/// Each slot is a socket protecting one circuit. A circuit has power
/// only while its socket holds an intact fuse; this is reported to the
/// LighthouseGameManager, which combines it with the switches and the
/// generator. Pulling a good fuse out also cuts its circuit.
///
/// The "BlownFuse" fault (configured in the GameManager's fault list)
/// calls BlowRandomFuse when it activates. The fault is resolved once
/// every slot holds an intact fuse again.
/// </summary>
[DisallowMultipleComponent]
public class FuseBox : MonoBehaviour
{
    [Serializable]
    private class FuseSlot
    {
        public PowerCircuit circuit;

        public XRSocketInteractor socket;

        [NonSerialized] public bool lastReportedOk;

        [NonSerialized] public bool hasReported;
    }

    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    [SerializeField] private LighthouseGameManager gameManager;

    [SerializeField] private FuseSlot[] slots = Array.Empty<FuseSlot>();

    [Header("Fault")]
    [SerializeField] private string faultId = "BlownFuse";

    // =========================================================
    // EFFECTS
    // =========================================================

    [Header("Effects")]
    [Tooltip("Optional. A short electrical pop is generated if empty.")]
    [SerializeField] private AudioClip blowClip;

    [SerializeField, Range(0f, 1f)] private float blowVolume = 0.8f;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    private AudioSource audioSource;

    public string FaultId => faultId;

    // =========================================================
    // UNITY CALLBACKS
    // =========================================================

    private void Awake()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.minDistance = 1f;
        audioSource.maxDistance = 15f;

        if (blowClip == null)
            blowClip = CreatePopClip();
    }

    private void Start()
    {
        if (gameManager == null)
            gameManager = LighthouseGameManager.Instance;

        if (gameManager == null)
        {
            Debug.LogError("[FuseBox] No LighthouseGameManager found.", this);
            enabled = false;
        }
    }

    private void Update()
    {
        bool allIntact = true;

        foreach (FuseSlot slot in slots)
        {
            if (slot == null || slot.socket == null)
                continue;

            bool ok = HasIntactFuse(slot);
            allIntact &= ok;

            if (slot.hasReported && slot.lastReportedOk == ok)
                continue;

            slot.hasReported = true;
            slot.lastReportedOk = ok;

            gameManager.SetCircuitFuse(slot.circuit, ok);
        }

        if (allIntact && gameManager.IsFaultActive(faultId))
        {
            gameManager.ResolveFault(faultId);

            Log("Every slot holds an intact fuse again. Fault resolved.");
        }
    }

    // =========================================================
    // FAULT
    // =========================================================

    /// <summary>
    /// Blows one randomly chosen intact fuse. Wire this to the BlownFuse
    /// fault definition's On Fault Activated event.
    /// </summary>
    public void BlowRandomFuse()
    {
        List<Fuse> candidates = new List<Fuse>();

        foreach (FuseSlot slot in slots)
        {
            Fuse fuse = GetSeatedFuse(slot);

            if (fuse != null && !fuse.IsBlown)
                candidates.Add(fuse);
        }

        if (candidates.Count == 0)
        {
            // Nothing left to blow (every slot is already empty or blown).
            Log("No intact fuse to blow. Resolving the fault immediately.");

            if (gameManager != null && gameManager.IsFaultActive(faultId))
                gameManager.ResolveFault(faultId);

            return;
        }

        Fuse victim = candidates[UnityEngine.Random.Range(0, candidates.Count)];
        victim.SetBlown(true);

        if (blowClip != null)
        {
            audioSource.transform.position = transform.position;
            audioSource.PlayOneShot(blowClip, blowVolume);
        }

        Log($"Fuse '{victim.name}' blew.");
    }

    /// <summary>The circuit a blown fuse belongs to, for the tutorial.</summary>
    public bool TryGetBlownSlot(out XRSocketInteractor socket, out Fuse fuse)
    {
        foreach (FuseSlot slot in slots)
        {
            Fuse seated = GetSeatedFuse(slot);

            if (seated != null && seated.IsBlown)
            {
                socket = slot.socket;
                fuse = seated;
                return true;
            }
        }

        socket = null;
        fuse = null;
        return false;
    }

    /// <summary>The circuit slot sockets (not the spare rack).</summary>
    public IEnumerable<XRSocketInteractor> SlotSockets
    {
        get
        {
            foreach (FuseSlot slot in slots)
            {
                if (slot != null && slot.socket != null)
                    yield return slot.socket;
            }
        }
    }

    /// <summary>True if the given interactor is one of the circuit slots.</summary>
    public bool IsSlotSocket(object interactor)
    {
        foreach (FuseSlot slot in slots)
        {
            if (slot != null && slot.socket != null &&
                ReferenceEquals(slot.socket, interactor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>First slot that is empty, for the tutorial.</summary>
    public XRSocketInteractor GetEmptySlot()
    {
        foreach (FuseSlot slot in slots)
        {
            if (slot != null && slot.socket != null && !slot.socket.hasSelection)
                return slot.socket;
        }

        return null;
    }

    // =========================================================
    // HELPERS
    // =========================================================

    private static Fuse GetSeatedFuse(FuseSlot slot)
    {
        if (slot == null || slot.socket == null || !slot.socket.hasSelection)
            return null;

        return slot.socket.firstInteractableSelected is Component component
            ? component.GetComponent<Fuse>()
            : null;
    }

    private static bool HasIntactFuse(FuseSlot slot)
    {
        Fuse fuse = GetSeatedFuse(slot);
        return fuse != null && !fuse.IsBlown;
    }

    private static AudioClip CreatePopClip()
    {
        const int sampleRate = 44100;
        const float duration = 0.35f;

        int count = Mathf.CeilToInt(sampleRate * duration);
        float[] samples = new float[count];

        System.Random random = new System.Random(7);

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / sampleRate;

            // Sharp crack of noise plus a short low thump.
            float noise = (float)(random.NextDouble() * 2.0 - 1.0);
            float crack = noise * Mathf.Exp(-t * 45f);
            float thump = Mathf.Sin(2f * Mathf.PI * 90f * t) * Mathf.Exp(-t * 18f);

            samples[i] = (crack * 0.7f + thump * 0.5f) * 0.8f;
        }

        AudioClip clip = AudioClip.Create("FusePop", count, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void Log(string message)
    {
        if (enableDebugLogs)
            Debug.Log($"[FuseBox] {message}", this);
    }
}
