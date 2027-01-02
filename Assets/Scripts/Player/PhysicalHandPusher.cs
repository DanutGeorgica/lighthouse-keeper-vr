
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class PhysicalHandPusher : MonoBehaviour
{
    [SerializeField] private Transform trackingTarget;
    [SerializeField] private Vector3 localOffset;

    [Tooltip("A bigger jump than this in one step (a teleport, the pause menu) doesn't " +
             "push what lies in between.")]
    [SerializeField, Min(0.01f)] private float longestPush = 0.25f;

    private Rigidbody rb;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    /// <summary>Off while the menu is up, so the hands can't knock the controls.</summary>
    public void SetPushing(bool pushing)
    {
        if (pushing && trackingTarget != null)
            JumpToHand();

        rb.detectCollisions = pushing;
    }

    private void JumpToHand()
    {
        rb.position = trackingTarget.TransformPoint(localOffset);
        rb.rotation = trackingTarget.rotation;
    }

    private void FixedUpdate()
    {
        if (trackingTarget == null)
            return;

        Vector3 targetPosition =
            trackingTarget.TransformPoint(localOffset);

        Quaternion targetRotation = trackingTarget.rotation;

        if (Vector3.Distance(rb.position, targetPosition) > longestPush)
        {
            JumpToHand();
            return;
        }

        rb.MovePosition(targetPosition);
        rb.MoveRotation(targetRotation);
    }
}
