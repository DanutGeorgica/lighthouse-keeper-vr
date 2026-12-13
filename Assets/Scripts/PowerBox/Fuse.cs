
using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// A grabbable cartridge fuse. Good and blown fuses are the same prefab:
/// blowing a fuse only swaps which visual is shown, so a fuse already
/// sitting in a socket stays there.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(XRGrabInteractable))]
public class Fuse : MonoBehaviour
{
    [Header("State")]
    [SerializeField] private bool startsBlown;

    [Header("Visuals")]
    [Tooltip("Shown while the fuse is intact.")]
    [SerializeField] private GameObject goodVisual;

    [Tooltip("Shown once the fuse has blown (soot band, red indicator pin).")]
    [SerializeField] private GameObject blownVisual;

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private bool isBlown;

    public bool IsBlown => isBlown;

    /// <summary>Raised when the fuse blows (or is reset).</summary>
    public event Action<Fuse> BlownChanged;

    private void Awake()
    {
        ApplyState(startsBlown, false);
    }

    public void SetBlown(bool blown)
    {
        if (isBlown == blown)
            return;

        ApplyState(blown, true);
    }

    private void ApplyState(bool blown, bool notify)
    {
        isBlown = blown;

        if (goodVisual != null)
            goodVisual.SetActive(!blown);

        if (blownVisual != null)
            blownVisual.SetActive(blown);

        if (notify)
            BlownChanged?.Invoke(this);
    }
}
