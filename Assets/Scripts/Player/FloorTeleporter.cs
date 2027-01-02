using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

/// <summary>
/// Moves the player between the lighthouse floors with a short fade, and puts them back
/// in the control room if they ever end up below the tower floors (fell off the balcony, etc.).
/// Lives on the XR Origin. Ladders and arrow plaques call <see cref="TeleportTo"/>.
/// </summary>
public class FloorTeleporter : MonoBehaviour
{
    [SerializeField] private TeleportationProvider teleportationProvider;
    [SerializeField] private ScreenFader screenFader;
    [SerializeField] private float fadeOutTime = 0.18f;
    [SerializeField] private float holdTime = 0.08f;
    [SerializeField] private float fadeInTime = 0.22f;

    [Header("Fall guard")]
    [Tooltip("If the XR Origin drops below this world height it is sent to the respawn point.")]
    [SerializeField] private float fallLimitY = 13.5f;
    [SerializeField] private Transform respawnPoint;

    [Header("Events")]
    [SerializeField] private UnityEvent onTeleported;

    private bool busy;

    public void TeleportTo(Transform destination)
    {
        if (busy || destination == null || teleportationProvider == null) return;
        busy = true;

        if (screenFader != null)
            screenFader.FadeThrough(fadeOutTime, holdTime, fadeInTime, () => Move(destination));
        else
            Move(destination);
    }

    private void Move(Transform destination)
    {
        var request = new TeleportRequest
        {
            destinationPosition = destination.position,
            destinationRotation = destination.rotation,
            matchOrientation = MatchOrientation.TargetUpAndForward,
            requestTime = Time.time,
        };
        teleportationProvider.QueueTeleportRequest(request);
        busy = false;
        onTeleported.Invoke();
    }

    private void LateUpdate()
    {
        // Teleporting is off in the pause menu, so wait for the player to come back.
        if (!busy && Time.timeScale > 0f && respawnPoint != null && transform.position.y < fallLimitY)
            TeleportTo(respawnPoint);
    }
}
