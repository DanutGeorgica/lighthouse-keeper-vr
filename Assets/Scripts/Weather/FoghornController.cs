
using UnityEngine;

[DisallowMultipleComponent]
public class FoghornController : MonoBehaviour
{
    [Header("Audio")]
    [Tooltip("Optional. Added automatically (3D, carries far) if empty.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Optional. A deep two-tone foghorn blast is generated if empty.")]
    [SerializeField] private AudioClip foghornClip;

    [SerializeField, Range(0f, 1f)] private float volume = 1f;

    [Tooltip("Seconds before the horn can sound again (it can't overlap itself).")]
    [SerializeField, Min(0f)] private float cooldown = 3f;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    private float lastPlayTime = -9999f;

    private void Awake()
    {
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1f;
            audioSource.rolloffMode = AudioRolloffMode.Linear;
            audioSource.minDistance = 15f;
            audioSource.maxDistance = 600f;
            audioSource.dopplerLevel = 0f;
        }

        if (foghornClip == null)
            foghornClip = CreateFoghornClip();
    }

    /// <summary>
    /// Sounds the horn. Returns false while the previous blast is still
    /// going (so the GameManager doesn't count it twice).
    /// </summary>
    public bool PlayFoghorn()
    {
        if (audioSource == null || foghornClip == null)
        {
            Debug.LogWarning("[Foghorn] Missing AudioSource or clip!", this);
            return false;
        }

        if (Time.time - lastPlayTime < cooldown)
            return false;

        lastPlayTime = Time.time;
        audioSource.PlayOneShot(foghornClip, volume);

        if (enableDebugLogs)
        {
            Debug.Log("[Foghorn] Playing foghorn.", this);
        }

        return true;
    }

    /// <summary>
    /// A classic lighthouse diaphone: a long, deep, slightly buzzy note
    /// that drops into a low grunt at the end.
    /// </summary>
    private static AudioClip CreateFoghornClip()
    {
        const int sampleRate = 22050;
        const float seconds = 3.2f;
        const float dropAt = 2.4f;
        int count = (int)(sampleRate * seconds);
        float[] samples = new float[count];
        float phase = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)sampleRate;

            // Main note, then the falling grunt.
            float frequency = t < dropAt
                ? 82f
                : Mathf.Lerp(82f, 55f, (t - dropAt) / (seconds - dropAt));

            phase += Mathf.PI * 2f * frequency / sampleRate;

            float attack = Mathf.Clamp01(t / 0.25f);
            float release = Mathf.Clamp01((seconds - t) / 0.3f);
            float envelope = attack * release;

            // Odd harmonics give the reedy, buzzing diaphone sound.
            float sample =
                Mathf.Sin(phase) * 0.55f +
                Mathf.Sin(phase * 2f) * 0.18f +
                Mathf.Sin(phase * 3f) * 0.22f +
                Mathf.Sin(phase * 5f) * 0.09f +
                Mathf.Sin(phase * 7f) * 0.04f;

            samples[i] = Mathf.Clamp(sample * envelope * 0.75f, -1f, 1f);
        }

        AudioClip clip = AudioClip.Create("Foghorn", count, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
