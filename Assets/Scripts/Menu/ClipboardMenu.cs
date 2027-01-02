using UnityEngine;

/// <summary>
/// The keeper's clipboard: start menu, pause menu and "are you sure?" pages.
/// It is placed in front of the player when it opens and stays there, unless they
/// move or turn well away from it. The buttons are wired in the inspector.
/// </summary>
public class ClipboardMenu : MonoBehaviour
{
    [Header("Parts")]
    [Tooltip("Model + canvas; switched on and off.")]
    [SerializeField] private GameObject board;
    [SerializeField] private GameObject startPage;
    [SerializeField] private GameObject pausePage;
    [SerializeField] private GameObject restartPage;
    [SerializeField] private GameObject quitPage;
    [SerializeField] private GameObject tutorialTick;

    [Header("Touch")]
    [Tooltip("On the canvas. After a page change it ignores presses until the fingers are off the paper, " +
             "so one touch can't also press what is underneath on the next page.")]
    [SerializeField] private CanvasGroup buttons;
    [SerializeField] private Transform[] fingertips;
    [SerializeField, Min(0f)] private float pageChangeDelay = 0.25f;

    [Header("Placement")]
    [SerializeField] private Transform head;
    [SerializeField, Min(0.2f)] private float distance = 0.6f;
    [SerializeField] private float heightOffset = -0.1f;
    [Tooltip("Comes closer than Distance rather than sitting inside a wall.")]
    [SerializeField, Min(0.2f)] private float minDistance = 0.38f;
    [SerializeField] private LayerMask obstacles = 1;
    [Tooltip("Follows after the head has moved this far...")]
    [SerializeField] private float followDistance = 0.45f;
    [Tooltip("...or turned this far away from it.")]
    [SerializeField] private float followAngle = 70f;
    [SerializeField] private float followDelay = 0.6f;

    [Header("Sound")]
    [SerializeField, Range(0f, 1f)] private float tapVolume = 0.35f;

    private readonly RaycastHit[] hits = new RaycastHit[16];
    private AudioSource source;
    private AudioClip tapClip;
    private Vector3 headWhenPlaced;
    private float awayTime;
    private float pageChangedAt;

    public bool IsOpen => board.activeSelf;

    private void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.ignoreListenerPause = true; // heard while the game's sound is paused
        tapClip = CreateTapClip();
    }

    public void ShowStart(bool tutorial)
    {
        ShowTutorialChoice(tutorial);
        Open(startPage);
    }

    public void ShowPause() => Open(pausePage);

    public void Hide() => board.SetActive(false);

    public void ShowTutorialChoice(bool on) => tutorialTick.SetActive(on);

    /// <summary>Changes the page without moving the clipboard. Used by the buttons.</summary>
    public void ShowPage(GameObject page)
    {
        startPage.SetActive(page == startPage);
        pausePage.SetActive(page == pausePage);
        restartPage.SetActive(page == restartPage);
        quitPage.SetActive(page == quitPage);

        buttons.blocksRaycasts = false;
        pageChangedAt = Time.unscaledTime;
    }

    public void PlayTap() => source.PlayOneShot(tapClip, tapVolume);

    private void Open(GameObject page)
    {
        ShowPage(page);
        board.SetActive(true);
        Place();
    }

    private void LateUpdate()
    {
        if (!board.activeSelf)
            return;

        if (!buttons.blocksRaycasts &&
            Time.unscaledTime - pageChangedAt > pageChangeDelay &&
            !IsTouched())
        {
            buttons.blocksRaycasts = true;
        }

        bool away =
            Vector3.Distance(head.position, headWhenPlaced) > followDistance ||
            Vector3.Angle(FlatForward(), Flat(transform.position - head.position)) > followAngle;

        awayTime = away ? awayTime + Time.unscaledDeltaTime : 0f;

        if (awayTime > followDelay)
            Place();
    }

    private bool IsTouched()
    {
        foreach (Transform fingertip in fingertips)
        {
            // the paper faces local -Z
            Vector3 p = board.transform.InverseTransformPoint(fingertip.position);
            if (Mathf.Abs(p.x) < 0.16f && Mathf.Abs(p.y) < 0.21f && p.z > -0.025f && p.z < 0.1f)
                return true;
        }

        return false;
    }

    private void Place()
    {
        awayTime = 0f;
        headWhenPlaced = head.position;

        Vector3 offset = FlatForward() * distance + Vector3.up * heightOffset;
        Vector3 direction = offset.normalized;
        float reach = offset.magnitude;

        int count = Physics.SphereCastNonAlloc(
            head.position, 0.12f, direction, hits, reach, obstacles, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            // Something in the player's own hands shouldn't push the menu into their face.
            if (hits[i].distance > 0f && hits[i].rigidbody == null)
                reach = Mathf.Min(reach, hits[i].distance);
        }

        transform.position = head.position + direction * Mathf.Max(reach, minDistance);
        transform.rotation = Quaternion.LookRotation(transform.position - head.position, Vector3.up);
    }

    private Vector3 FlatForward()
    {
        Vector3 forward = Flat(head.forward);
        // looking straight up or down
        return forward.sqrMagnitude > 0.01f ? forward.normalized : Flat(head.up).normalized;
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>A short, dull pencil tap.</summary>
    private static AudioClip CreateTapClip()
    {
        const int rate = 44100;
        float[] data = new float[rate / 12];
        System.Random random = new System.Random(7);
        float low = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)rate;
            low += ((float)random.NextDouble() * 2f - 1f - low) * 0.25f;
            data[i] = (low * 0.6f + Mathf.Sin(2f * Mathf.PI * 420f * t) * 0.4f) * Mathf.Exp(-t * 75f);
        }

        AudioClip clip = AudioClip.Create("ClipboardTap", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
