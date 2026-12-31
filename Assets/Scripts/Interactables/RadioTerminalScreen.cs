using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// CRT look for the radio terminal. The GameManager still writes the
/// message, frequency and response texts; this only animates them:
/// warm-up / shutdown with the radio's power, typewriter reveal of new
/// transmissions, a blinking cursor, the inverted bar behind the
/// selected response and the glow of the screen glass.
/// </summary>
public class RadioTerminalScreen : MonoBehaviour
{
    private enum PowerState { Off, WarmingUp, On, ShuttingDown }

    [Header("References")]
    [SerializeField] private LighthouseGameManager gameManager;

    [Tooltip("Glass of the CRT; its emission follows the screen brightness.")]
    [SerializeField] private Renderer screenGlass;

    [Tooltip("Everything shown on the screen while it is on.")]
    [SerializeField] private CanvasGroup screenContent;

    [Tooltip("Bright line drawn during warm-up and shutdown.")]
    [SerializeField] private RectTransform powerLine;

    [SerializeField] private TMP_Text headerText;
    [SerializeField] private TMP_Text messageText;

    [Tooltip("Response texts, in order (the same ones the GameManager writes).")]
    [SerializeField] private TMP_Text[] responseTexts;

    [Tooltip("Number label for each response row.")]
    [SerializeField] private TMP_Text[] responseNumbers;

    [Tooltip("Inverted bar behind each response, shown when it is selected.")]
    [SerializeField] private Graphic[] selectionBars;

    [SerializeField] private TMP_Text cursor;

    [Header("Header Texts")]
    [SerializeField] private string idleHeader = "STANDING BY";
    [SerializeField] private string incomingHeader = "INCOMING TRANSMISSION";
    [SerializeField] private string sentHeader = "TRANSMISSION SENT";
    [SerializeField] private float sentHeaderDuration = 2.5f;

    [Header("Typing")]
    [SerializeField] private float messageCharactersPerSecond = 45f;
    [SerializeField] private float responseCharactersPerSecond = 90f;
    [SerializeField] private float cursorBlinkPeriod = 0.9f;

    [Header("Power")]
    [SerializeField] private float warmUpDuration = 0.45f;
    [SerializeField] private float shutdownDuration = 0.25f;

    [Header("Response Numbers")]
    [SerializeField] private Color numberColor = new Color(0.62f, 1f, 0.68f);

    [Tooltip("Number color on the bright bar of the selected response.")]
    [SerializeField] private Color selectedNumberColor = new Color(0.02f, 0.10f, 0.04f);

    [Header("Glow")]
    [ColorUsage(false, true)]
    [SerializeField] private Color glassGlow = new Color(0.03f, 0.16f, 0.06f);
    [SerializeField] private float newMessageFlickerDuration = 0.3f;

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private PowerState state = PowerState.Off;
    private float stateTime;
    private float brightness;

    private string trackedMessage;
    private float revealedMessage;
    private float revealedResponses;
    private float flickerTimer;
    private float sentTimer;

    private MaterialPropertyBlock glassBlock;

    private void Start()
    {
        if (gameManager == null)
            gameManager = FindFirstObjectByType<LighthouseGameManager>();

        if (gameManager != null)
            gameManager.RadioResponseSubmitted += HandleResponseSubmitted;

        glassBlock = new MaterialPropertyBlock();

        bool powered = gameManager != null && gameManager.IsRadioPowered;
        SetState(powered ? PowerState.On : PowerState.Off);
        brightness = powered ? 1f : 0f;
        RestartTyping();
        ApplyVisuals();
    }

    private void OnDestroy()
    {
        if (gameManager != null)
            gameManager.RadioResponseSubmitted -= HandleResponseSubmitted;
    }

    private void HandleResponseSubmitted(string response)
    {
        sentTimer = sentHeaderDuration;
    }

    private void Update()
    {
        if (gameManager == null)
            return;

        float dt = Time.deltaTime;
        stateTime += dt;

        UpdatePower();
        UpdateMessageTracking();

        if (state == PowerState.On)
        {
            revealedMessage += messageCharactersPerSecond * dt;

            if (revealedMessage >= MessageLength)
                revealedResponses += responseCharactersPerSecond * dt;
        }

        flickerTimer = Mathf.Max(0f, flickerTimer - dt);
        sentTimer = Mathf.Max(0f, sentTimer - dt);

        ApplyVisuals();
    }

    private void LateUpdate()
    {
        UpdateCursor();
    }

    // =========================================================
    // POWER
    // =========================================================

    private void UpdatePower()
    {
        bool powered = gameManager.IsRadioPowered;

        switch (state)
        {
            case PowerState.Off:
                if (powered)
                    SetState(PowerState.WarmingUp);
                break;

            case PowerState.WarmingUp:
                if (!powered)
                    SetState(PowerState.ShuttingDown);
                else if (stateTime >= warmUpDuration)
                {
                    SetState(PowerState.On);
                    RestartTyping();
                }
                break;

            case PowerState.On:
                if (!powered)
                    SetState(PowerState.ShuttingDown);
                break;

            case PowerState.ShuttingDown:
                if (stateTime >= shutdownDuration)
                    SetState(powered ? PowerState.WarmingUp : PowerState.Off);
                break;
        }
    }

    private void SetState(PowerState next)
    {
        state = next;
        stateTime = 0f;
    }

    // =========================================================
    // TYPING
    // =========================================================

    private void UpdateMessageTracking()
    {
        string message = gameManager.CurrentRadioMessage;

        if (message == trackedMessage)
            return;

        trackedMessage = message;
        RestartTyping();

        if (message != null)
            flickerTimer = newMessageFlickerDuration;
    }

    private void RestartTyping()
    {
        trackedMessage = gameManager != null ? gameManager.CurrentRadioMessage : null;
        revealedMessage = 0f;
        revealedResponses = 0f;
    }

    private int MessageLength =>
        messageText != null && messageText.text != null ? messageText.text.Length : 0;

    // =========================================================
    // VISUALS
    // =========================================================

    private void ApplyVisuals()
    {
        float contentAlpha;
        float lineWidth = 0f;
        float lineHeight = 0f;
        float lineAlpha = 0f;

        switch (state)
        {
            case PowerState.WarmingUp:
            {
                float t = Mathf.Clamp01(stateTime / warmUpDuration);
                // First a line grows from the centre, then it opens up into the picture.
                lineWidth = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.45f));
                lineHeight = Mathf.SmoothStep(0.012f, 1f, Mathf.Clamp01((t - 0.45f) / 0.55f));
                lineAlpha = 1f - Mathf.Clamp01((t - 0.6f) / 0.4f);
                contentAlpha = Mathf.Clamp01((t - 0.55f) / 0.45f);
                brightness = t;
                break;
            }

            case PowerState.ShuttingDown:
            {
                float t = Mathf.Clamp01(stateTime / shutdownDuration);
                // The picture collapses into a line, then into a fading dot.
                lineHeight = Mathf.Lerp(0.3f, 0.012f, Mathf.Clamp01(t / 0.4f));
                lineWidth = 1f - Mathf.SmoothStep(0f, 0.97f, Mathf.Clamp01((t - 0.4f) / 0.6f));
                lineAlpha = 1f - Mathf.Clamp01((t - 0.75f) / 0.25f);
                contentAlpha = 0f;
                brightness = 1f - t;
                break;
            }

            case PowerState.On:
                contentAlpha = 1f;
                brightness = 1f;
                break;

            default:
                contentAlpha = 0f;
                brightness = 0f;
                break;
        }

        if (flickerTimer > 0f && state == PowerState.On)
        {
            float flicker = 0.55f + 0.45f * Mathf.PerlinNoise(Time.time * 40f, 0.3f);
            contentAlpha *= flicker;
        }

        if (screenContent != null)
            screenContent.alpha = contentAlpha;

        if (powerLine != null)
        {
            bool showLine = lineAlpha > 0.001f && lineWidth > 0.001f;

            if (powerLine.gameObject.activeSelf != showLine)
                powerLine.gameObject.SetActive(showLine);

            if (showLine)
            {
                powerLine.localScale = new Vector3(lineWidth, lineHeight, 1f);

                Graphic g = powerLine.GetComponent<Graphic>();

                if (g != null)
                {
                    Color c = g.color;
                    c.a = lineAlpha;
                    g.color = c;
                }
            }
        }

        ApplyGlassGlow(contentAlpha);
        ApplyTexts();
    }

    private void ApplyGlassGlow(float contentAlpha)
    {
        if (screenGlass == null)
            return;

        float level = Mathf.Max(brightness * 0.6f, contentAlpha);

        screenGlass.GetPropertyBlock(glassBlock);
        glassBlock.SetColor(EmissionColorId, glassGlow * level);
        screenGlass.SetPropertyBlock(glassBlock);
    }

    private void ApplyTexts()
    {
        bool hasMessage = !string.IsNullOrEmpty(gameManager.CurrentRadioMessage);

        if (headerText != null)
        {
            headerText.text = hasMessage
                ? incomingHeader
                : sentTimer > 0f ? sentHeader : idleHeader;
        }

        if (messageText != null)
            messageText.maxVisibleCharacters = Mathf.FloorToInt(revealedMessage);

        float remaining = revealedResponses;

        for (int i = 0; i < (responseTexts != null ? responseTexts.Length : 0); i++)
        {
            TMP_Text option = responseTexts[i];

            if (option == null)
                continue;

            int length = option.text != null ? option.text.Length : 0;
            bool started = hasMessage && length > 0 && remaining > 0f;

            option.maxVisibleCharacters = Mathf.FloorToInt(Mathf.Max(0f, remaining));
            remaining -= length + 4; // short pause between rows

            bool selected = started && gameManager.SelectedRadioResponseIndex == i;

            if (responseNumbers != null && i < responseNumbers.Length && responseNumbers[i] != null)
            {
                responseNumbers[i].enabled = started;
                responseNumbers[i].color = selected ? selectedNumberColor : numberColor;
            }

            if (selectionBars != null && i < selectionBars.Length && selectionBars[i] != null)
                selectionBars[i].enabled = selected;
        }
    }

    // =========================================================
    // CURSOR
    // =========================================================

    private void UpdateCursor()
    {
        if (cursor == null)
            return;

        bool blinkOn = Mathf.Repeat(Time.time, cursorBlinkPeriod) < cursorBlinkPeriod * 0.5f;
        bool typing = false;

        TMP_Text target = messageText;
        int visible = Mathf.FloorToInt(revealedMessage);

        if (messageText != null && visible >= MessageLength)
        {
            visible = MessageLength;

            // Follow the response currently being typed.
            float remaining = revealedResponses;

            for (int i = 0; i < (responseTexts != null ? responseTexts.Length : 0); i++)
            {
                TMP_Text option = responseTexts[i];
                int length = option != null && option.text != null ? option.text.Length : 0;

                if (option != null && length > 0 && remaining > 0f && remaining < length)
                {
                    target = option;
                    visible = Mathf.FloorToInt(remaining);
                    typing = true;
                    break;
                }

                remaining -= length + 4;
            }
        }
        else
        {
            typing = true;
        }

        bool show = state == PowerState.On && target != null && (typing || blinkOn);

        if (cursor.enabled != show)
            cursor.enabled = show;

        if (!show)
            return;

        if (target.havePropertiesChanged)
            target.ForceMeshUpdate();

        TMP_TextInfo info = target.textInfo;

        if (info == null || info.characterCount == 0)
        {
            cursor.rectTransform.position = target.rectTransform.TransformPoint(
                new Vector3(target.rectTransform.rect.xMin, target.rectTransform.rect.yMax - target.fontSize, 0f));
            return;
        }

        int index = Mathf.Clamp(visible, 0, info.characterCount) - 1;
        Vector3 local;

        if (index < 0)
        {
            TMP_CharacterInfo first = info.characterInfo[0];
            local = new Vector3(first.origin, first.baseLine, 0f);
        }
        else
        {
            TMP_CharacterInfo ci = info.characterInfo[index];
            local = new Vector3(ci.xAdvance, ci.baseLine, 0f);
        }

        cursor.rectTransform.position = target.rectTransform.TransformPoint(local);
    }
}
