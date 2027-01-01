using UnityEngine;

/// <summary>
/// Wets the lighthouse windows with the weather: drops and streaks build up
/// in mist and fog banks and dry off again when it clears. Sits on a second
/// copy of the glass mesh that uses the RainOnGlass shader. While the glass
/// is dry the renderer is off, so it costs nothing on Quest.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Renderer))]
public class RainOnGlass : MonoBehaviour
{
    private static readonly int WetnessId = Shader.PropertyToID("_Wetness");

    [SerializeField] private WeatherSystem weather;

    [Header("Wetness per weather state (0 = dry)")]
    [SerializeField, Range(0f, 1f)] private float clear;
    [SerializeField, Range(0f, 1f)] private float mist = 0.45f;
    [SerializeField, Range(0f, 1f)] private float fogBank = 1f;

    [Header("Timing")]
    [Tooltip("Seconds for dry glass to get fully wet.")]
    [SerializeField, Min(0.1f)] private float wetTime = 25f;

    [Tooltip("Seconds for fully wet glass to dry.")]
    [SerializeField, Min(0.1f)] private float dryTime = 40f;

    private Renderer glass;
    private MaterialPropertyBlock block;
    private float wetness;

    /// <summary>How wet the glass is right now, 0-1.</summary>
    public float Wetness => wetness;

    private void Awake()
    {
        glass = GetComponent<Renderer>();
        block = new MaterialPropertyBlock();
        wetness = Target();
        Apply();
    }

    private void Update()
    {
        float target = Target();

        if (Mathf.Approximately(wetness, target))
            return;

        float time = target > wetness ? wetTime : dryTime;
        wetness = Mathf.MoveTowards(wetness, target, Time.deltaTime / time);
        Apply();
    }

    private float Target()
    {
        if (weather == null)
            return clear;

        switch (weather.CurrentState)
        {
            case WeatherSystem.WeatherState.FogBank: return fogBank;
            case WeatherSystem.WeatherState.Mist: return mist;
            default: return clear;
        }
    }

    private void Apply()
    {
        glass.enabled = wetness > 0.001f;
        block.SetFloat(WetnessId, wetness);
        glass.SetPropertyBlock(block);
    }
}
