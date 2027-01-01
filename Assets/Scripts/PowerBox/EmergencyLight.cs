using UnityEngine;
using UnityEngine.Events;

// Battery backup lamp. Comes on (with a short start-up flicker) whenever the
// interior lights lose power - switch off, blown fuse, generator out of fuel
// or stalled - and fades out again once mains power is back.
// It must NOT be in the game manager's interiorLights list.
[DisallowMultipleComponent]
public class EmergencyLight : MonoBehaviour
{
    private static readonly int EmissionColorId =
        Shader.PropertyToID("_EmissionColor");

    [Header("References")]
    [SerializeField]
    private LighthouseGameManager gameManager;

    [SerializeField]
    private Light lamp;

    [Tooltip("Optional: renderer whose glass glows while the lamp is on.")]
    [SerializeField]
    private Renderer glassRenderer;

    [Tooltip("Material slot of the glass on glassRenderer. " +
             "That material needs emission enabled.")]
    [SerializeField, Min(0)]
    private int glassMaterialIndex;

    [Header("Look")]
    [SerializeField, Min(0f)]
    private float onIntensity = 2.5f;

    [ColorUsage(false, true)]
    [SerializeField]
    private Color glassEmission = new Color(2.4f, 0.55f, 0.08f);

    [Tooltip("Seconds between the power cut and the lamp kicking in.")]
    [SerializeField, Min(0f)]
    private float switchOnDelay = 0.6f;

    [Tooltip("Seconds of flicker before the lamp settles.")]
    [SerializeField, Min(0f)]
    private float flickerTime = 0.7f;

    [SerializeField, Min(0.01f)]
    private float fadeOutTime = 0.5f;

    [Tooltip("Slow brightness wobble while lit (0 = steady).")]
    [SerializeField, Range(0f, 0.3f)]
    private float wobble = 0.06f;

    [Header("Events")]
    public UnityEvent onSwitchedOn;
    public UnityEvent onSwitchedOff;

    private MaterialPropertyBlock block;
    private bool active;
    private float stateTime;
    private float level;
    private float appliedLevel = -1f;

    public bool IsOn => active;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (lamp != null)
            lamp.intensity = 0f;
        Apply(0f);
    }

    private void OnEnable()
    {
        if (gameManager != null)
            gameManager.InteriorLightsPoweredChanged += OnPowerChanged;
    }

    private void OnDisable()
    {
        if (gameManager != null)
            gameManager.InteriorLightsPoweredChanged -= OnPowerChanged;
    }

    private void Start()
    {
        // Pick up the current state. It goes through the normal switch-on
        // delay, so if the game manager powers the lights up during its own
        // start-up the lamp never shows.
        if (gameManager != null && !gameManager.AreInteriorLightsPowered)
        {
            active = true;
            stateTime = 0f;
        }
    }

    private void OnPowerChanged(bool powered)
    {
        bool wantOn = !powered;
        if (wantOn == active)
            return;

        active = wantOn;
        stateTime = 0f;

        if (active)
            onSwitchedOn?.Invoke();
        else
            onSwitchedOff?.Invoke();
    }

    private void Update()
    {
        stateTime += Time.deltaTime;

        if (active)
        {
            if (stateTime < switchOnDelay)
            {
                level = Mathf.MoveTowards(level, 0f,
                    Time.deltaTime / fadeOutTime);
            }
            else if (stateTime < switchOnDelay + flickerTime)
            {
                // Battery relay catching: stutters that get steadier.
                float t = (stateTime - switchOnDelay) / flickerTime;
                float noise = Mathf.PerlinNoise(stateTime * 22f, 0.37f);
                level = noise > 0.55f - t * 0.5f ? Mathf.Lerp(0.5f, 1f, t) : 0.05f;
            }
            else
            {
                float w = (Mathf.PerlinNoise(Time.time * 0.8f, 1.7f) - 0.5f) * 2f;
                level = 1f + w * wobble;
            }
        }
        else
        {
            level = Mathf.MoveTowards(level, 0f,
                Time.deltaTime / fadeOutTime);
        }

        Apply(level);
    }

    private void Apply(float value)
    {
        if (Mathf.Approximately(value, appliedLevel))
            return;
        appliedLevel = value;

        if (lamp != null)
        {
            lamp.intensity = onIntensity * value;
            // No per-pixel light cost on Quest while it is dark.
            lamp.enabled = value > 0.001f;
        }

        if (glassRenderer != null)
        {
            glassRenderer.GetPropertyBlock(block, glassMaterialIndex);
            block.SetColor(EmissionColorId, glassEmission * value);
            glassRenderer.SetPropertyBlock(block, glassMaterialIndex);
        }
    }
}
