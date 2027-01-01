using UnityEngine;

/// <summary>
/// A ladder between two floors. Grabbing it (<see cref="Climb"/>) sends the player to the other end;
/// the arrow plaques call <see cref="GoUp"/> / <see cref="GoDown"/>.
/// </summary>
public class LadderTeleport : MonoBehaviour
{
    [SerializeField] private FloorTeleporter teleporter;
    [SerializeField] private Transform player;
    [Tooltip("Where the player stands after climbing down.")]
    [SerializeField] private Transform bottomAnchor;
    [Tooltip("Where the player stands after climbing up.")]
    [SerializeField] private Transform topAnchor;

    public void GoUp() => teleporter.TeleportTo(topAnchor);

    public void GoDown() => teleporter.TeleportTo(bottomAnchor);

    /// <summary>Climb to whichever end of the ladder the player is not on.</summary>
    public void Climb()
    {
        float middle = (bottomAnchor.position.y + topAnchor.position.y) * 0.5f;
        if (player.position.y < middle) GoUp();
        else GoDown();
    }
}
