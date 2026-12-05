
using UnityEngine;

[DisallowMultipleComponent]
public class BoatRouteTestTrigger : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private BoatSpawner boatSpawner;

    [SerializeField] private BoatRoute routeToAssign;

    [Header("Target Boat")]
    [SerializeField, Min(0)] private int activeBoatIndex = 0;

    [ContextMenu("Assign Route To Active Boat")]
    public void AssignRouteToActiveBoat()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning(
                "[BoatRouteTestTrigger] Enter Play Mode first.",
                this
            );

            return;
        }

        if (boatSpawner == null)
        {
            Debug.LogError(
                "[BoatRouteTestTrigger] BoatSpawner is not assigned!",
                this
            );

            return;
        }

        if (routeToAssign == null)
        {
            Debug.LogError(
                "[BoatRouteTestTrigger] Route is not assigned!",
                this
            );

            return;
        }

        GameObject boat =
            boatSpawner.GetActiveBoat(activeBoatIndex);

        if (boat == null)
        {
            Debug.LogWarning(
                "[BoatRouteTestTrigger] No active boat at index " +
                activeBoatIndex + "!",
                this
            );

            return;
        }

        bool success = boatSpawner.AssignRouteToBoat(
            boat,
            routeToAssign
        );

        if (success)
        {
            Debug.Log(
                $"[BoatRouteTestTrigger] Assigned route " +
                $"'{routeToAssign.name}' to '{boat.name}'.",
                this
            );
        }
        else
        {
            Debug.LogError(
                "[BoatRouteTestTrigger] Route assignment failed!",
                this
            );
        }
    }
}
