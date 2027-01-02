using UnityEngine;

/// <summary>
/// A dial with a needle. Wire SetValue (0-1), SetLit and SetTremble to whatever
/// it should show. The face glows while lit, so it can be read in the dark.
/// </summary>
[DisallowMultipleComponent]
public class NeedleGauge : MonoBehaviour
{
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [Header("Needle")]
    [Tooltip("Modelled pointing at the middle of the scale.")]
    [SerializeField] private Transform needle;

    [Tooltip("The axis pointing out of the dial, towards the player.")]
    [SerializeField] private Vector3 needleAxis = Vector3.forward;

    [Tooltip("Degrees from the middle of the scale to either end.")]
    [SerializeField] private float halfSweep = 115f;

    [Tooltip("Seconds the needle takes to settle.")]
    [SerializeField, Min(0.01f)] private float settleTime = 0.35f;

    [Tooltip("How far the needle shakes at full tremble, in degrees.")]
    [SerializeField, Min(0f)] private float trembleAngle = 2.5f;

    [Header("Face")]
    [Tooltip("Its glowing materials go dark while the dial isn't lit.")]
    [SerializeField] private Renderer face;

    [SerializeField] private bool startsLit;

    [Header("Runtime Information (Play Mode)")]
    [SerializeField, Range(0f, 1f)] private float value;
    [SerializeField, Range(0f, 1f)] private float shownValue;
    [SerializeField, Range(0f, 1f)] private float tremble;
    [SerializeField] private bool isLit;

    private Quaternion needleRest;
    private float velocity;

    public float Value => value;

    public float ShownValue => shownValue;

    private void Awake()
    {
        needleRest = needle.localRotation;
        ApplyLit(startsLit);
        ApplyNeedle(0f);
    }

    private void Update()
    {
        // Paused: SmoothDamp can't work with a time step of 0.
        if (Time.deltaTime <= 0f)
            return;

        shownValue = Mathf.Clamp01(Mathf.SmoothDamp(shownValue, value, ref velocity, settleTime));

        float shake = (Mathf.PerlinNoise(Time.time * 14f, 0.5f) - 0.5f) * 2f;
        ApplyNeedle(shake * trembleAngle * tremble);
    }

    public void SetValue(float newValue) => value = Mathf.Clamp01(newValue);

    public void SetTremble(float amount) => tremble = Mathf.Clamp01(amount);

    public void SetLit(bool lit)
    {
        if (isLit != lit)
            ApplyLit(lit);
    }

    private void ApplyNeedle(float extraAngle)
    {
        // Clockwise as seen by the player.
        float angle = Mathf.Lerp(-halfSweep, halfSweep, shownValue) + extraAngle;
        needle.localRotation = needleRest * Quaternion.AngleAxis(angle, needleAxis);
    }

    private void ApplyLit(bool lit)
    {
        isLit = lit;

        if (face == null)
            return;

        MaterialPropertyBlock dark = null;

        if (!lit)
        {
            dark = new MaterialPropertyBlock();
            dark.SetColor(EmissionColorId, Color.black);
        }

        for (int i = 0; i < face.sharedMaterials.Length; i++)
            face.SetPropertyBlock(dark, i);
    }
}
