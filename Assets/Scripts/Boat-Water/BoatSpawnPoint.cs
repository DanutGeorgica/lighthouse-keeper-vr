
using UnityEngine;

[DisallowMultipleComponent]
public class BoatSpawnPoint : MonoBehaviour
{
    [Header("Initial Route")]
    [SerializeField] private BoatRoute initialRoute;

    public BoatRoute InitialRoute => initialRoute;

    public Transform SpawnTransform => transform;
}
