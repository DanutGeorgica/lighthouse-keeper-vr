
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
    // RUNTIME INFORMATION
    // =========================================================

    private bool hasAppliedInitialState;

    private bool lastGeneratorState;
    private bool lastFresnelState;
    private bool lastMechanicalState;
    private bool lastFuseState;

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
        // Generator: only warn when fuel is actually depleted.
        bool generatorEmpty =
            gameManager.GeneratorFuelCapacity > 0f &&
            gameManager.CurrentGeneratorFuel <= generatorEmptyThreshold;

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

        hasAppliedInitialState = true;
    }
}
