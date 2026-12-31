using UnityEngine;

/// <summary>
/// The "GeneratorMalfunction" fault: the engine stalls and the beacon goes
/// dark. The pull cord then needs a few pulls before the engine catches
/// again; once it runs, the fault is resolved.
///
/// Wiring: the GameManager's GeneratorMalfunction fault calls Stall from
/// its On Fault Activated event. The pull cord keeps calling
/// GeneratorController.StartGenerator as before.
/// </summary>
[DisallowMultipleComponent]
public class GeneratorStall : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GeneratorController generator;

    [Tooltip("Optional. Uses LighthouseGameManager.Instance if empty.")]
    [SerializeField] private LighthouseGameManager gameManager;

    [Header("Fault")]
    [SerializeField] private string faultId = "GeneratorMalfunction";

    [Tooltip("Cord pulls needed to restart (inclusive range). The last pull catches.")]
    [SerializeField] private Vector2Int pullsToRestart = new Vector2Int(3, 4);

    [Header("Effects")]
    [Tooltip("Optional. Puffs when the engine stalls and on each failed pull.")]
    [SerializeField] private ParticleSystem smokePuff;

    [Tooltip("Optional. An engine dying down is generated if empty.")]
    [SerializeField] private AudioClip stallClip;

    [Tooltip("Optional. A short cough is generated if empty.")]
    [SerializeField] private AudioClip coughClip;

    [SerializeField, Range(0f, 1f)] private float volume = 0.8f;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    private AudioSource audioSource;

    public string FaultId => faultId;

    public bool IsStalled => generator != null && generator.IsStalled;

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
        audioSource.maxDistance = 20f;

        if (stallClip == null)
            stallClip = CreateStallClip();

        if (coughClip == null)
            coughClip = CreateCoughClip();
    }

    private void OnEnable()
    {
        if (generator == null)
            return;

        generator.StateChanged += HandleStateChanged;
        generator.StartAttemptFailed += HandleStartAttemptFailed;
    }

    private void OnDisable()
    {
        if (generator == null)
            return;

        generator.StateChanged -= HandleStateChanged;
        generator.StartAttemptFailed -= HandleStartAttemptFailed;
    }

    private void Start()
    {
        if (gameManager == null)
            gameManager = LighthouseGameManager.Instance;

        if (generator == null || gameManager == null)
        {
            Debug.LogError("[GeneratorStall] Missing generator or GameManager reference.", this);
            enabled = false;
        }
    }

    // =========================================================
    // FAULT (wired to the GameManager's fault event)
    // =========================================================

    public void Stall()
    {
        if (generator == null)
            return;

        int min = Mathf.Max(1, pullsToRestart.x);
        int max = Mathf.Max(min, pullsToRestart.y);
        int pulls = Random.Range(min, max + 1);

        if (!generator.Stall(pulls))
        {
            // Not running (empty or already off): nothing to stall.
            // Hand the fault back so it can come round again later.
            Log("Generator isn't running. Cancelling the stall fault.");
            ResolveFault();
            return;
        }

        PlayEffect(stallClip);
        Log($"Engine stalled. {pulls} pulls to restart.");
    }

    private void HandleStateChanged(GeneratorController.GeneratorState state)
    {
        if (state != GeneratorController.GeneratorState.Running)
            return;

        if (gameManager != null && gameManager.IsFaultActive(faultId))
        {
            Log("Engine caught again. Fault resolved.");
            ResolveFault();
        }
    }

    private void HandleStartAttemptFailed(int pullsLeft)
    {
        PlayEffect(coughClip);
    }

    private void ResolveFault()
    {
        LighthouseGameManager manager = gameManager != null ? gameManager : LighthouseGameManager.Instance;

        if (manager != null && manager.IsFaultActive(faultId))
            manager.ResolveFault(faultId);
    }

    // =========================================================
    // EFFECTS
    // =========================================================

    private void PlayEffect(AudioClip clip)
    {
        if (clip != null)
            audioSource.PlayOneShot(clip, volume);

        if (smokePuff != null)
            smokePuff.Play();
    }

    /// <summary>Engine firing slower and slower, then a last thump.</summary>
    private static AudioClip CreateStallClip()
    {
        const int sampleRate = 22050;
        const float seconds = 1.6f;
        int count = (int)(sampleRate * seconds);
        float[] samples = new float[count];
        System.Random random = new System.Random(11);

        float t = 0f;
        float interval = 0.06f;
        while (t < seconds - 0.2f)
        {
            AddThump(samples, sampleRate, t, 0.9f - t * 0.4f, random);
            t += interval;
            interval *= 1.18f;
        }

        return MakeClip("GeneratorStall", samples, sampleRate);
    }

    /// <summary>Two or three quick, uneven pops: a cough that doesn't catch.</summary>
    private static AudioClip CreateCoughClip()
    {
        const int sampleRate = 22050;
        int count = (int)(sampleRate * 0.7f);
        float[] samples = new float[count];
        System.Random random = new System.Random(5);

        AddThump(samples, sampleRate, 0.00f, 0.9f, random);
        AddThump(samples, sampleRate, 0.11f, 0.7f, random);
        AddThump(samples, sampleRate, 0.27f, 0.5f, random);

        return MakeClip("GeneratorCough", samples, sampleRate);
    }

    private static void AddThump(float[] samples, int sampleRate, float start, float gain, System.Random random)
    {
        int begin = (int)(start * sampleRate);
        int length = (int)(0.12f * sampleRate);

        for (int i = 0; i < length && begin + i < samples.Length; i++)
        {
            float t = i / (float)sampleRate;
            float noise = (float)(random.NextDouble() * 2.0 - 1.0);
            float body = Mathf.Sin(t * Mathf.PI * 2f * (70f - t * 120f)) * Mathf.Exp(-t * 28f);
            float rattle = noise * Mathf.Exp(-t * 60f);
            samples[begin + i] += (body * 0.8f + rattle * 0.35f) * gain;
        }
    }

    private static AudioClip MakeClip(string name, float[] samples, int sampleRate)
    {
        for (int i = 0; i < samples.Length; i++)
            samples[i] = Mathf.Clamp(samples[i], -1f, 1f);

        AudioClip clip = AudioClip.Create(name, samples.Length, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void Log(string message)
    {
        if (enableDebugLogs)
            Debug.Log("[GeneratorStall] " + message, this);
    }
}
