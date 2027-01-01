using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// CRT look for the radio terminal. The GameManager still writes the
/// message, frequency and response texts; this only animates them:
/// warm-up / shutdown with the radio's power, typewriter reveal of new
/// transmissions, a blinking cursor, the inverted bar behind the
/// selected response and the glow of the screen glass.
/// Also shows the signal strength (bars + screen static), which follows
/// how well the radio is tuned to the current transmission, and plays the
/// terminal's sounds (typing ticks, message beep, static hiss); the sounds
/// are generated in code, so no audio files are needed.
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

    [Header("Signal")]
    [Tooltip("Signal bars, weakest first.")]
    [SerializeField] private Graphic[] signalBars;

    [SerializeField] private Color signalBarOn = new Color(0.36f, 0.95f, 0.48f, 1f);
    [SerializeField] private Color signalBarOff = new Color(0.17f, 0.52f, 0.25f, 0.35f);

    [Tooltip("Noise drawn over the screen; stronger when the signal is weak.")]
    [SerializeField] private RawImage staticOverlay;

    [SerializeField, Range(0f, 1f)] private float maxStaticAlpha = 0.32f;

    [Tooltip("Optional. A fog bank costs one bar.")]
    [SerializeField] private WeatherSystem weather;

    [Tooltip("A boat farther than this from the terminal costs one bar.")]
    [SerializeField] private float farBoatDistance = 120f;

    [Tooltip("Seconds per bar when the signal changes.")]
    [SerializeField] private float barStepTime = 0.12f;

    [Header("Sound")]
    [Tooltip("Optional. Sounds are generated in code.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Optional looping source for the static hiss.")]
    [SerializeField] private AudioSource hissSource;

    [SerializeField, Range(0f, 1f)] private float tickVolume = 0.18f;
    [SerializeField, Range(0f, 1f)] private float beepVolume = 0.35f;
    [SerializeField, Range(0f, 1f)] private float hissVolume = 0.12f;

    [Tooltip("One typing tick every this many characters.")]
    [SerializeField, Min(1)] private int charactersPerTick = 2;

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

    private float shownSignal;
    private float barStepTimer;
    private float tuningCrackle;
    private int lastFrequency = -1;
    private int lastTickCount;

    private AudioClip tickClip;
    private AudioClip beepClip;
    private AudioClip sentClip;
    private AudioClip hissClip;

    /// <summary>Signal strength shown on the bars, 0-5.</summary>
    public int SignalBars => Mathf.RoundToInt(shownSignal);

    private void Start()
    {
        if (gameManager == null)
            gameManager = FindFirstObjectByType<LighthouseGameManager>();

        if (gameManager != null)
            gameManager.RadioResponseSubmitted += HandleResponseSubmitted;

        glassBlock = new MaterialPropertyBlock();

        if (weather == null)
            weather = FindFirstObjectByType<WeatherSystem>();

        SetUpStatic();
        SetUpSounds();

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
        PlayOneShot(sentClip, beepVolume);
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

        UpdateSignal(dt);
        UpdateTypingTicks();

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
        {
            flickerTimer = newMessageFlickerDuration;

            if (state == PowerState.On)
                PlayOneShot(beepClip, beepVolume);
        }
    }

    private void RestartTyping()
    {
        trackedMessage = gameManager != null ? gameManager.CurrentRadioMessage : null;
        revealedMessage = 0f;
        revealedResponses = 0f;
        lastTickCount = 0;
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
        ApplySignalVisuals(contentAlpha);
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
    // SIGNAL
    // =========================================================

    private float TargetSignal()
    {
        if (string.IsNullOrEmpty(gameManager.CurrentRadioMessage))
            return 1f; // just the carrier while standing by

        int difference = Mathf.Abs(
            gameManager.CurrentRadioFrequency - gameManager.RequiredRadioFrequency);

        // Off-frequency never shows more than 2 bars, so tuned (3-5) reads clearly.
        if (difference > 0)
            return Mathf.Max(0, 3 - difference);

        float signal = 5f;

        if (weather != null && weather.IsFogBankActive)
            signal -= 1f;

        GameObject boat = gameManager.CurrentRadioTargetBoat;

        if (boat != null &&
            Vector3.Distance(boat.transform.position, transform.position) > farBoatDistance)
            signal -= 1f;

        return signal;
    }

    private void UpdateSignal(float dt)
    {
        int frequency = gameManager.CurrentRadioFrequency;

        if (lastFrequency >= 0 && frequency != lastFrequency)
            tuningCrackle = 0.35f; // burst of static while turning the dial

        lastFrequency = frequency;
        tuningCrackle = Mathf.Max(0f, tuningCrackle - dt);

        // Bars move one step at a time, like a real meter settling.
        float target = state == PowerState.On ? TargetSignal() : 0f;
        barStepTimer -= dt;

        if (barStepTimer <= 0f && !Mathf.Approximately(shownSignal, target))
        {
            shownSignal = Mathf.MoveTowards(shownSignal, target, 1f);
            barStepTimer = barStepTime;
        }

        if (hissSource != null)
        {
            bool audible = state == PowerState.On;
            float volume = audible ? StaticAmount() * hissVolume : 0f;
            hissSource.volume = Mathf.MoveTowards(hissSource.volume, volume, dt * 0.5f);

            if (hissSource.volume > 0.001f && !hissSource.isPlaying)
                hissSource.Play();
            else if (hissSource.volume <= 0.001f && hissSource.isPlaying)
                hissSource.Stop();
        }
    }

    private float StaticAmount()
    {
        float weak = 1f - shownSignal / 5f;
        return Mathf.Clamp01(weak * weak + tuningCrackle * 1.5f);
    }

    private void ApplySignalVisuals(float contentAlpha)
    {
        if (signalBars != null)
        {
            int lit = Mathf.RoundToInt(shownSignal);

            // The top lit bar wavers a little when the signal isn't full.
            bool waver = lit > 0 && lit < signalBars.Length &&
                         Mathf.PerlinNoise(Time.time * 3f, 0.6f) < 0.3f;

            for (int i = 0; i < signalBars.Length; i++)
            {
                if (signalBars[i] == null)
                    continue;

                bool on = i < lit && !(waver && i == lit - 1);
                signalBars[i].color = on ? signalBarOn : signalBarOff;
            }
        }

        if (staticOverlay != null)
        {
            float alpha = StaticAmount() * maxStaticAlpha * contentAlpha;
            bool show = alpha > 0.002f;

            if (staticOverlay.enabled != show)
                staticOverlay.enabled = show;

            if (show)
            {
                Color c = staticOverlay.color;
                c.a = alpha;
                staticOverlay.color = c;

                // Jump the noise around every frame instead of regenerating it.
                Rect uv = staticOverlay.uvRect;
                uv.position = new Vector2(Random.value, Random.value);
                staticOverlay.uvRect = uv;
            }
        }
    }

    private void SetUpStatic()
    {
        if (staticOverlay == null || staticOverlay.texture != null)
            return;

        const int w = 96, h = 72;
        Texture2D noise = new Texture2D(w, h, TextureFormat.R8, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Repeat,
            name = "TerminalStatic"
        };

        byte[] pixels = new byte[w * h];

        for (int i = 0; i < pixels.Length; i++)
        {
            // Mostly dark with bright specks, plus the odd bright row.
            float v = Random.value;
            v = v * v * v;

            if ((i / w) % 9 == 0)
                v = Mathf.Max(v, Random.value * 0.6f);

            pixels[i] = (byte)(v * 255f);
        }

        noise.SetPixelData(pixels, 0);
        noise.Apply(false, true);
        staticOverlay.texture = noise;
        staticOverlay.uvRect = new Rect(0f, 0f, 1f, 1f);
    }

    // =========================================================
    // SOUND
    // =========================================================

    private void UpdateTypingTicks()
    {
        if (state != PowerState.On || audioSource == null)
            return;

        int typed = Mathf.FloorToInt(revealedMessage);

        if (typed > MessageLength)
            typed = MessageLength + Mathf.FloorToInt(revealedResponses);

        if (typed < lastTickCount)
            lastTickCount = typed;

        if (typed - lastTickCount >= charactersPerTick && !FinishedTyping())
        {
            lastTickCount = typed;
            audioSource.pitch = Random.Range(0.92f, 1.08f);
            audioSource.PlayOneShot(tickClip, tickVolume);
        }
    }

    private bool FinishedTyping()
    {
        if (Mathf.FloorToInt(revealedMessage) < MessageLength)
            return false;

        int total = 0;

        for (int i = 0; i < (responseTexts != null ? responseTexts.Length : 0); i++)
        {
            if (responseTexts[i] != null && responseTexts[i].text != null)
                total += responseTexts[i].text.Length + 4;
        }

        return revealedResponses >= total;
    }

    private void PlayOneShot(AudioClip clip, float volume)
    {
        if (audioSource == null || clip == null)
            return;

        audioSource.pitch = 1f;
        audioSource.PlayOneShot(clip, volume);
    }

    private void SetUpSounds()
    {
        const int rate = 44100;

        tickClip = MakeTone("TerminalTick", rate, new[] { 0.012f }, 0f, 1900f, true);
        beepClip = MakeTone("TerminalBeep", rate, new[] { 0.07f, 0.07f }, 0.06f, 1250f, false);
        sentClip = MakeTone("TerminalSent", rate, new[] { 0.05f, 0.09f }, 0.03f, 880f, false);

        int hissLength = rate; // one second, loops
        float[] hiss = new float[hissLength];
        float low = 0f;

        for (int i = 0; i < hissLength; i++)
        {
            // Filtered noise with slow crackle, softer than white noise.
            float n = Random.value * 2f - 1f;
            low = Mathf.Lerp(low, n, 0.35f);
            float crackle = Random.value < 0.0008f ? Random.Range(-0.8f, 0.8f) : 0f;
            hiss[i] = low * 0.5f + crackle;
        }

        // Fade the loop seam.
        for (int i = 0; i < 200; i++)
        {
            float t = i / 200f;
            hiss[i] *= t;
            hiss[hissLength - 1 - i] *= t;
        }

        hissClip = AudioClip.Create("TerminalHiss", hissLength, 1, rate, false);
        hissClip.SetData(hiss, 0);

        if (hissSource != null)
        {
            hissSource.clip = hissClip;
            hissSource.loop = true;
            hissSource.playOnAwake = false;
            hissSource.volume = 0f;
        }
    }

    /// <summary>Square-ish beeps of the given lengths with gaps between.</summary>
    private static AudioClip MakeTone(
        string name, int rate, float[] beeps, float gap, float frequency, bool click)
    {
        float total = 0f;

        foreach (float b in beeps)
            total += b + gap;

        float[] data = new float[Mathf.CeilToInt(total * rate)];
        int start = 0;

        foreach (float b in beeps)
        {
            int length = Mathf.CeilToInt(b * rate);

            for (int i = 0; i < length && start + i < data.Length; i++)
            {
                float t = i / (float)rate;
                float phase = Mathf.Repeat(t * frequency, 1f);
                float square = phase < 0.5f ? 1f : -1f;
                float sine = Mathf.Sin(t * frequency * Mathf.PI * 2f);
                float wave = Mathf.Lerp(sine, square, 0.35f);

                float envelope = click
                    ? Mathf.Exp(-i / (float)length * 5f)
                    : Mathf.Clamp01(i / (rate * 0.004f)) * Mathf.Clamp01((length - i) / (rate * 0.006f));

                data[start + i] = wave * envelope * 0.6f;
            }

            start += length + Mathf.CeilToInt(gap * rate);
        }

        AudioClip clip = AudioClip.Create(name, data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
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
