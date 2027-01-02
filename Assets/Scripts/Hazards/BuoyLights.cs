using System;
using UnityEngine;

/// <summary>
/// The lamps on the navigation buoys, switched from the control panel. They
/// flash slowly, one after the other, and take some of the generator's power.
/// </summary>
[DisallowMultipleComponent]
public class BuoyLights : MonoBehaviour
{
    [Serializable]
    private class Lamp
    {
        [Tooltip("The buoy's model. Its glass goes dark with the lamp.")]
        public Renderer body;

        [Tooltip("Visible from far away, even through haze.")]
        public Renderer glow;

        [Tooltip("Optional. Only useful on buoys close to the lighthouse.")]
        public Light light;
    }

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    [Header("References")]
    [Tooltip("Optional. Uses LighthouseGameManager.Instance if empty.")]
    [SerializeField] private LighthouseGameManager gameManager;

    [SerializeField] private PowerLoad powerLoad;

    [SerializeField] private Lamp[] lamps;

    [Tooltip("The glass in the buoy model's material list.")]
    [SerializeField, Min(0)] private int glassMaterialIndex = 6;

    [Tooltip("The icon next to the switch. Glows while the lamps have power.")]
    [SerializeField] private Renderer panelIcon;

    [Header("Power")]
    [Tooltip("Share of the load dial.")]
    [SerializeField, Range(0f, 1f)] private float load = 0.1f;

    [SerializeField, Min(0f)] private float fuelPerMinute = 0.05f;

    [Header("Flash")]
    [SerializeField, Min(1f)] private float flashPeriod = 4f;

    [Tooltip("Part of the period the lamp is bright.")]
    [SerializeField, Range(0.05f, 0.95f)] private float brightPart = 0.4f;

    [Tooltip("Brightness between the flashes.")]
    [SerializeField, Range(0f, 1f)] private float restBrightness = 0.2f;

    [SerializeField, Min(0.01f)] private float fadeTime = 0.35f;

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private bool isOn;
    [SerializeField] private bool isPowered;

    private float[] brightness;
    private float[] lightIntensities;
    private Color glassEmission;
    private Color iconEmission;
    private MaterialPropertyBlock block;

    public bool IsOn => isOn;

    public bool IsPowered => isPowered;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        brightness = new float[lamps.Length];
        lightIntensities = new float[lamps.Length];

        for (int i = 0; i < lamps.Length; i++)
        {
            if (lamps[i].light != null)
                lightIntensities[i] = lamps[i].light.intensity;

            glassEmission = lamps[i].body.sharedMaterials[glassMaterialIndex].GetColor(EmissionColorId);
            ShowLamp(i, 0f);
        }

        if (panelIcon != null)
            iconEmission = panelIcon.sharedMaterial.GetColor(EmissionColorId);

        ShowIcon(false);
    }

    private void Start()
    {
        if (gameManager == null)
            gameManager = LighthouseGameManager.Instance;
    }

    private void Update()
    {
        bool powered = isOn && gameManager != null && gameManager.IsGeneratorRunning;

        if (powered != isPowered)
        {
            isPowered = powered;
            ShowIcon(powered);

            if (powerLoad != null)
                powerLoad.SetConsumer(this, powered ? load : 0f, powered ? fuelPerMinute : 0f);
        }

        for (int i = 0; i < lamps.Length; i++)
        {
            float target = 0f;

            if (isPowered)
            {
                float phase = Mathf.Repeat(Time.time / flashPeriod + (float)i / lamps.Length, 1f);
                target = phase < brightPart ? 1f : restBrightness;
            }

            if (!Mathf.Approximately(brightness[i], target))
                ShowLamp(i, Mathf.MoveTowards(brightness[i], target, Time.deltaTime / fadeTime));
        }
    }

    /// <summary>Wired to the lever on the control panel.</summary>
    public void SetOn(bool on) => isOn = on;

    private void ShowLamp(int index, float value)
    {
        Lamp lamp = lamps[index];
        brightness[index] = value;

        lamp.glow.enabled = value > 0f;
        block.Clear();
        block.SetFloat(IntensityId, value);
        lamp.glow.SetPropertyBlock(block);

        block.Clear();
        block.SetColor(EmissionColorId, glassEmission * value);
        lamp.body.SetPropertyBlock(block, glassMaterialIndex);

        if (lamp.light != null)
        {
            lamp.light.enabled = value > 0f;
            lamp.light.intensity = lightIntensities[index] * value;
        }
    }

    private void ShowIcon(bool lit)
    {
        if (panelIcon == null)
            return;

        block.Clear();
        block.SetColor(EmissionColorId, lit ? iconEmission : Color.black);
        panelIcon.SetPropertyBlock(block);
    }
}
