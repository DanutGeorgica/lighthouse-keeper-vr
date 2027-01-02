using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Waiting (start menu), Playing, Paused.
///
/// - Waiting: the scripts in Hold Until Start stay switched off, so there are no
///   boats, faults, fog or tutorial until the player starts.
/// - Paused: time and sound stop. Head and hands keep moving.
/// - In both, walking and grabbing are off; only the clipboard can be used.
///   A loose object already in the hand stays there; controls that are part of the
///   lighthouse (knobs, levers, the pull cord, doors) are let go.
/// - Restart and quitting to the start menu reload the scene.
/// </summary>
[DefaultExecutionOrder(-1000)]
public class GameFlow : MonoBehaviour
{
    public enum FlowState
    {
        Waiting,
        Playing,
        Paused
    }

    [Header("Start")]
    [Tooltip("Off = the game begins right away when the scene loads (handy while testing).")]
    [SerializeField] private bool showStartMenu = true;

    [Tooltip("Switched off when the scene loads and back on when the game starts.")]
    [SerializeField] private Behaviour[] holdUntilStart;

    [Header("Pause")]
    [SerializeField] private InputAction pauseAction = new InputAction("Pause", InputActionType.Button);

    [Tooltip("Pause when the headset is taken off or the Quest menu opens (builds only).")]
    [SerializeField] private bool pauseOnHeadsetOff = true;

    [Header("References")]
    [SerializeField] private ClipboardMenu menu;
    [SerializeField] private ScreenFader screenFader;
    [SerializeField] private LighthouseGameManager gameManager;
    [SerializeField] private WeatherSystem weather;
    [SerializeField] private PassageCoordinator passages;
    [SerializeField] private TutorialManager tutorial;

    [Tooltip("The rig's Locomotion object: off while the menu is up.")]
    [SerializeField] private GameObject locomotion;

    [Tooltip("The rig's interactors: they can't grab or press game objects while the menu is up.")]
    [SerializeField] private XRBaseInteractor[] interactors;

    [Tooltip("The bodies that let the hands push levers and switches: off while the menu is up.")]
    [SerializeField] private PhysicalHandPusher[] handPushers;

    [Header("Fades (seconds)")]
    [SerializeField, Min(0f)] private float fadeOutTime = 0.5f;
    [SerializeField, Min(0f)] private float fadeInTime = 0.8f;

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private FlowState state = FlowState.Waiting;

    // Set by Restart: skip the start menu after the reload.
    private static bool restarting;

    private InteractionLayerMask[] normalLayers;
    private bool controlsLocked;
    private bool leaving;
    private bool pauseWhenFaded;

    public FlowState State => state;

    public bool TutorialWanted { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        restarting = false;
    }

    private void Awake()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;

        normalLayers = new InteractionLayerMask[interactors.Length];
        for (int i = 0; i < interactors.Length; i++)
            normalLayers[i] = interactors[i].interactionLayers;

        // Their Start() only runs once they are switched on again.
        SetHeld(true);
    }

    private void OnEnable()
    {
        pauseAction.Enable();
        pauseAction.performed += HandlePausePressed;
    }

    private void OnDisable()
    {
        pauseAction.performed -= HandlePausePressed;
        pauseAction.Disable();
    }

    private void OnDestroy()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    private void Start()
    {
        TutorialWanted = !PlayerSettings.TutorialDone;

        bool skipMenu = restarting || !showStartMenu;
        bool fadeIn = restarting;
        restarting = false;

        if (skipMenu)
        {
            BeginGame();
        }
        else
        {
            gameManager.AutomaticFaultsPaused = true;
            weather.WeatherPaused = true;
            passages.HazardsFrozen = true;
            SetControlsLocked(true);
            menu.ShowStart(TutorialWanted);
        }

        if (fadeIn || skipMenu == false)
            screenFader.FadeIn(fadeInTime);
    }

    private void Update()
    {
        // The headset came off during a fade.
        if (pauseWhenFaded && state == FlowState.Playing && !leaving && !screenFader.IsFading)
        {
            pauseWhenFaded = false;
            Pause();
        }

        if (!controlsLocked)
            return;

        // The game manager still runs its own Start, but no fuel burns behind the start menu.
        if (state == FlowState.Waiting && gameManager.enabled && gameManager.didStart)
            gameManager.enabled = false;

        // A hand that was holding something when the menu opened keeps it until it lets go.
        for (int i = 0; i < interactors.Length; i++)
        {
            if (interactors[i] != null && !interactors[i].hasSelection)
                interactors[i].interactionLayers = 0;
        }
    }

    // =========================================================
    // MENU BUTTONS (wired in the inspector)
    // =========================================================

    public void StartGame()
    {
        if (state != FlowState.Waiting || leaving)
            return;

        leaving = true;
        screenFader.FadeThrough(fadeOutTime, 0.2f, fadeInTime, () =>
        {
            leaving = false;
            menu.Hide();
            BeginGame();
        });
    }

    public void ToggleTutorial()
    {
        TutorialWanted = !TutorialWanted;
        menu.ShowTutorialChoice(TutorialWanted);
    }

    public void Resume()
    {
        if (state != FlowState.Paused || leaving)
            return;

        state = FlowState.Playing;
        menu.Hide();
        SetControlsLocked(false);
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    public void Restart()
    {
        Reload(true);
    }

    public void QuitToStartMenu()
    {
        Reload(false);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    /// <summary>Wired to the tutorial's On Tutorial Completed event.</summary>
    public void RememberTutorialDone()
    {
        PlayerSettings.TutorialDone = true;
    }

    // =========================================================
    // PAUSING
    // =========================================================

    private void HandlePausePressed(InputAction.CallbackContext context)
    {
        if (state == FlowState.Waiting && !leaving)
            menu.BringToFront();
        else if (state == FlowState.Paused)
            Resume();
        else
            Pause();
    }

    public void Pause()
    {
        // Not in the middle of a ladder fade either.
        if (state != FlowState.Playing || leaving || screenFader.IsFading)
            return;

        state = FlowState.Paused;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        SetControlsLocked(true);
        menu.ShowPause();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
            PauseForHeadset();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
            PauseForHeadset();
    }

    private void PauseForHeadset()
    {
        // In the editor, clicking another window would pause too.
        if (!pauseOnHeadsetOff || Application.isEditor || state == FlowState.Paused)
            return;

        Pause();
        pauseWhenFaded = state != FlowState.Paused;
    }

    // =========================================================
    // HELPERS
    // =========================================================

    private void BeginGame()
    {
        state = FlowState.Playing;

        gameManager.enabled = true;
        gameManager.AutomaticFaultsPaused = false;
        weather.WeatherPaused = false;
        passages.HazardsFrozen = false;
        tutorial.TutorialEnabled = TutorialWanted;

        SetHeld(false);
        SetControlsLocked(false);
    }

    private void Reload(bool startRightAway)
    {
        if (leaving)
            return;

        leaving = true;
        restarting = startRightAway;
        screenFader.FadeOut(fadeOutTime, () =>
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex));
    }

    private void SetHeld(bool held)
    {
        foreach (Behaviour behaviour in holdUntilStart)
        {
            if (behaviour != null)
                behaviour.enabled = !held;
        }
    }

    /// <summary>
    /// A held knob would keep turning while paused, and a held lever or cord would
    /// jump to wherever the hand has moved to once the game resumes.
    /// </summary>
    private void ReleaseFixedControls()
    {
        foreach (XRBaseInteractor interactor in interactors)
        {
            if (interactor == null || !interactor.hasSelection)
                continue;

            var held = interactor.interactablesSelected[0];
            bool loose = held is XRGrabInteractable && !held.transform.TryGetComponent(out Joint _);

            if (loose)
                continue;

            // Layers first, so the same press can't take hold of it again.
            interactor.interactionLayers = 0;

            if (interactor.hasSelection)
                interactor.interactionManager.CancelInteractorSelection((IXRSelectInteractor)interactor);
        }
    }

    private void SetControlsLocked(bool locked)
    {
        controlsLocked = locked;
        locomotion.SetActive(!locked);

        foreach (PhysicalHandPusher pusher in handPushers)
        {
            if (pusher != null)
                pusher.SetPushing(!locked);
        }

        if (locked)
        {
            ReleaseFixedControls();
            return;
        }

        for (int i = 0; i < interactors.Length; i++)
        {
            if (interactors[i] != null)
                interactors[i].interactionLayers = normalLayers[i];
        }
    }
}
