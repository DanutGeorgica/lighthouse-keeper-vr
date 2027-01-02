using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// A hinge lever that clicks into notches, like a boat's throttle. Let go of
/// it anywhere and it settles into the nearest one. For plain on/off levers
/// use LeverEvents.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(HingeJoint))]
public class LeverNotches : MonoBehaviour
{
    [Serializable] public class NotchEvent : UnityEvent<int> { }

    [Header("Notches")]
    [Tooltip("From the one nearest the player forwards, in degrees from upright.")]
    [SerializeField] private float[] notchAngles = { -40f, 0f, 40f };

    [Tooltip("The notch the lever is modelled in (0 = the first one).")]
    [SerializeField, Min(0)] private int startNotch = 1;

    [Tooltip("Enable this if the hinge's angle goes down when the lever is pushed forwards.")]
    [SerializeField] private bool forwardIsNegative = true;

    [Tooltip("Degrees past the halfway point before the next notch takes over.")]
    [SerializeField, Min(0f)] private float stickiness = 4f;

    [Header("Settling (when let go)")]
    [Tooltip("How quickly it falls into the notch. Higher = snappier.")]
    [SerializeField, Range(1f, 30f)] private float settleSpeed = 14f;

    [Tooltip("Top speed while settling, in degrees per second.")]
    [SerializeField, Min(1f)] private float maximumSpeed = 240f;

    [Header("Sound")]
    [Tooltip("Optional. A soft click is generated if empty.")]
    [SerializeField] private AudioClip clickClip;
    [SerializeField, Range(0f, 1f)] private float clickVolume = 0.5f;

    [Header("Events")]
    [Tooltip("The lever moved to another notch (0 = the first one).")]
    public NotchEvent onNotchChanged = new NotchEvent();

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private int currentNotch;
    [SerializeField] private float currentAngle;

    private HingeJoint hinge;
    private Rigidbody body;
    private XRGrabInteractable grab;
    private Transform mount;
    private Quaternion restRotation;
    private AudioSource audioSource;

    public int CurrentNotch => currentNotch;

    private void Awake()
    {
        hinge = GetComponent<HingeJoint>();
        body = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
        mount = transform.parent;
        restRotation = transform.localRotation;
        currentNotch = Mathf.Clamp(startNotch, 0, notchAngles.Length - 1);

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;
        audioSource.minDistance = 0.3f;
        audioSource.maxDistance = 6f;

        if (clickClip == null)
            clickClip = CreateClickClip();
    }

    private void FixedUpdate()
    {
        currentAngle = forwardIsNegative ? -MeasureAngle() : MeasureAngle();

        UpdateNotch();

        if (grab == null || !grab.isSelected)
            Settle();
    }

    /// <summary>
    /// HingeJoint.angle is sometimes NaN when the lever is almost upright, so
    /// this measures the turn since the start instead. Against the original
    /// parent, because a held grabbable is taken out of it.
    /// </summary>
    private float MeasureAngle()
    {
        Vector3 axis = hinge.axis.normalized;
        Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right);
        Quaternion turned = Quaternion.Inverse(mount.rotation * restRotation) * transform.rotation;
        return Vector3.SignedAngle(side, turned * side, axis);
    }

    private void UpdateNotch()
    {
        int nearest = currentNotch;
        float best = Mathf.Abs(currentAngle - notchAngles[currentNotch]) - stickiness;

        for (int i = 0; i < notchAngles.Length; i++)
        {
            float distance = Mathf.Abs(currentAngle - notchAngles[i]);

            if (distance < best)
            {
                best = distance;
                nearest = i;
            }
        }

        if (nearest == currentNotch)
            return;

        currentNotch = nearest;
        audioSource.PlayOneShot(clickClip, clickVolume);
        onNotchChanged?.Invoke(currentNotch);
    }

    /// <summary>
    /// Turns the lever itself instead of using the hinge's spring, which is
    /// unstable on a part this light.
    /// </summary>
    private void Settle()
    {
        float error = notchAngles[currentNotch] - currentAngle;

        if (Mathf.Abs(error) < 0.2f)
        {
            body.angularVelocity = Vector3.zero;
            return;
        }

        float speed = Mathf.Clamp(error * settleSpeed, -maximumSpeed, maximumSpeed) * Mathf.Deg2Rad;
        Vector3 axis = transform.TransformDirection(hinge.axis).normalized;
        body.angularVelocity = axis * (forwardIsNegative ? -speed : speed);
    }

    private static AudioClip CreateClickClip()
    {
        const int rate = 22050;
        float[] data = new float[rate / 20];
        var random = new System.Random(3);

        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)rate;
            float knock = Mathf.Sin(t * 2f * Mathf.PI * 420f) * Mathf.Exp(-t * 130f);
            float tick = ((float)random.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 700f);
            data[i] = knock * 0.6f + tick * 0.4f;
        }

        AudioClip clip = AudioClip.Create("LeverClick", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
