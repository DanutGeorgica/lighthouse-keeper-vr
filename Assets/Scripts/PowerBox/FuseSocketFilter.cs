
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Hover and select filter for fuse sockets: only objects with a Fuse
/// component can be hovered over or snapped into the socket, so tools
/// and other props are ignored. Add it to the socket's Starting Hover
/// Filters and Starting Select Filters lists.
/// </summary>
[DisallowMultipleComponent]
public class FuseSocketFilter : MonoBehaviour, IXRHoverFilter, IXRSelectFilter
{
    public bool canProcess => isActiveAndEnabled;

    public bool Process(
        IXRHoverInteractor interactor,
        IXRHoverInteractable interactable)
    {
        return IsFuse(interactable);
    }

    public bool Process(
        IXRSelectInteractor interactor,
        IXRSelectInteractable interactable)
    {
        return IsFuse(interactable);
    }

    private static bool IsFuse(IXRInteractable interactable)
    {
        return interactable is Component component &&
               component.GetComponent<Fuse>() != null;
    }
}
