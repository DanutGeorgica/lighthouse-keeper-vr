
using UnityEngine;

[DisallowMultipleComponent]
public class ControlPanelWarningLights : MonoBehaviour
{
    private static readonly int EmissionColorId =
        Shader.PropertyToID("_EmissionColor");

    // =========================================================
    // GENERATOR WARNING
    // =========================================================

    [Header("Generator Warning")]
    [SerializeField]
    private WarningIndicator generatorIndicator =
        new WarningIndicator();

    [Tooltip("Fuel amount at or below which the empty-fuel warning activates.")]
    [SerializeField, Min(0f)]
    private float generatorEmptyThreshold = 0.01f;

    [Tooltip("While this fault (the engine stall) is active the generator " +
             "lamp blinks. An empty tank keeps it lit steadily.")]
    [SerializeField]
    private string generatorStallFaultId = "GeneratorMalfunction";

    [Tooltip("Seconds for one on/off cycle of the stall blink.")]
    [SerializeField, Min(0.1f)]
    private float generatorBlinkPeriod = 0.8f;

    // =========================================================
    // FRESNEL WARNING
    // =========================================================

    [Header("Fresnel Cleaning Warning")]
    [SerializeField]
    private WarningIndicator fresnelIndicator =
        new WarningIndicator();

    // =========================================================
    // MECHANICAL WARNING
    // =========================================================

    [Header("Mechanical Fault Warning")]
    [SerializeField]
    private WarningIndicator mechanicalIndicator =
        new WarningIndicator();

    [SerializeField]
    private string mechanicalFaultId = "BeaconMechanicalFault";

    // =========================================================
    // FUSE WARNING
    // =========================================================

    [Header("Fuse Warning")]
    [Tooltip("Lit while any circuit's fuse is blown or missing.")]
    [SerializeField]
    private WarningIndicator fuseIndicator =
        new WarningIndicator();

    // =========================================================
    // FOG WARNING
    // =========================================================

    [Header("Fog Warning")]
    [Tooltip("Lit while a fog bank is in. Blinks while a boat is lost " +
             "in it, waiting for the foghorn.")]
    [SerializeField]
    private WarningIndicator fogIndicator =
        new WarningIndicator();

    [Tooltip("Optional. Found in the scene if empty.")]
    [SerializeField]
    private WeatherSystem weatherSystem;

    [Tooltip("Optional. Found in the scene if empty.")]
    [SerializeField]
    private FogNavigation fogNavigation;

    [Tooltip("Seconds for one on/off cycle of the lost-boat blink.")]
    [SerializeField, Min(0.1f)]
    private float fogBlinkPeriod = 0.6f;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    private bool hasAppliedInitialState;

    private bool lastGeneratorState;
    private bool lastFresnelState;
    private bool lastMechanicalState;
    private bool lastFuseState;
    private bool lastFogState;

    // =========================================================
    // WARNING INDICATOR
    // =========================================================

    [System.Serializable]
    private class WarningIndicator
    {
        [Tooltip("Renderer of the separate lamp lens mesh.")]
        [SerializeField] private Renderer lensRenderer;

        [Tooltip("Emission colour when the warning is active.")]
        [SerializeField] private Color emissionColor = Color.white;

        [Tooltip("Emission brightness multiplier.")]
        [SerializeField, Min(0f)]
        private float emissionIntensity = 2.5f;

        private MaterialPropertyBlock propertyBlock;

        public void SetLit(bool lit)
        {
            if (lensRenderer == null)
                return;

            if (propertyBlock == null)
                propertyBlock = new MaterialPropertyBlock();

            lensRenderer.GetPropertyBlock(propertyBlock);

            Color finalColor = lit
                ? emissionColor * emissionIntensity
                : Color.black;

            propertyBlock.SetColor(
                EmissionColorId,
                finalColor
            );

            lensRenderer.SetPropertyBlock(propertyBlock);
        }
    }

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void OnEnable()
    {
        hasAppliedInitialState = false;
    }

    private void Start()
    {
        if (weatherSystem == null)
            weatherSystem = FindFirstObjectByType<WeatherSystem>();

        if (fogNavigation == null)
            fogNavigation = FindFirstObjectByType<FogNavigation>();
    }

    // =========================================================
    // UPDATE
    // =========================================================

    private void Update()
    {
        LighthouseGameManager gameManager =
            LighthouseGameManager.Instance;

        if (gameManager == null)
            return;

        UpdateWarningStates(gameManager);
    }

    private void UpdateWarningStates(
        LighthouseGameManager gameManager)
    {
        // Generator: steady when the tank is empty, blinking while the
        // engine has stalled (needs a few cord pulls). Empty wins.
        bool generatorOutOfFuel =
            gameManager.GeneratorFuelCapacity > 0f &&
            gameManager.CurrentGeneratorFuel <= generatorEmptyThreshold;

        bool generatorStalled =
            gameManager.IsFaultActive(generatorStallFaultId);

        bool blinkOn =
            Mathf.Repeat(Time.time, generatorBlinkPeriod) <
            generatorBlinkPeriod * 0.5f;

        bool generatorEmpty =
            generatorOutOfFuel || (generatorStalled && blinkOn);

        // Fresnel: active while cleaning is required.
        bool fresnelNeedsCleaning =
            gameManager.IsFresnelCleaningRequired;

        // Mechanical: check the configured fault ID.
        bool mechanicalFaultActive =
            gameManager.IsFaultActive(mechanicalFaultId);

        // Fuses: any circuit without an intact fuse (blown or pulled out).
        bool fuseProblem = false;

        foreach (PowerCircuit circuit in
                 (PowerCircuit[])System.Enum.GetValues(typeof(PowerCircuit)))
        {
            if (!gameManager.IsCircuitFuseOk(circuit))
            {
                fuseProblem = true;
                break;
            }
        }

        // Fog: steady during a fog bank, blinking while a boat is lost
        // in it (the foghorn is needed).
        bool fogBank =
            weatherSystem != null && weatherSystem.IsFogBankActive;

        bool boatLost =
            fogNavigation != null && fogNavigation.AnyBoatLost;

        bool fogBlinkOn =
            Mathf.Repeat(Time.time, fogBlinkPeriod) <
            fogBlinkPeriod * 0.5f;

        bool fogLit = boatLost ? fogBlinkOn : fogBank;

        // Update only when a state changes.
        if (!hasAppliedInitialState ||
            generatorEmpty != lastGeneratorState)
        {
            generatorIndicator.SetLit(generatorEmpty);
            lastGeneratorState = generatorEmpty;
        }

        if (!hasAppliedInitialState ||
            fresnelNeedsCleaning != lastFresnelState)
        {
            fresnelIndicator.SetLit(fresnelNeedsCleaning);
            lastFresnelState = fresnelNeedsCleaning;
        }

        if (!hasAppliedInitialState ||
            mechanicalFaultActive != lastMechanicalState)
        {
            mechanicalIndicator.SetLit(mechanicalFaultActive);
            lastMechanicalState = mechanicalFaultActive;
        }

        if (!hasAppliedInitialState ||
            fuseProblem != lastFuseState)
        {
            fuseIndicator.SetLit(fuseProblem);
            lastFuseState = fuseProblem;
        }

        if (!hasAppliedInitialState ||
            fogLit != lastFogState)
        {
            fogIndicator.SetLit(fogLit);
            lastFogState = fogLit;
        }

        hasAppliedInitialState = true;
    }
}
