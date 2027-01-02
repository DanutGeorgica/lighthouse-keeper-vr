using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Glove shown in place of the controller model. Grip closes the hand, trigger curls
/// the index finger (grip without trigger = pointing).
/// Wire the Near-Far Interactor's Select Entered / Select Exited events to
/// OnSelectEntered / OnSelectExited to hide the glove while something is held.
/// </summary>
public class GloveHand : MonoBehaviour
{
    static readonly int GripId = Animator.StringToHash("Grip");
    static readonly int TriggerId = Animator.StringToHash("Trigger");

    [SerializeField] private Animator animator;
    [SerializeField] private XRInputValueReader<float> gripInput = new XRInputValueReader<float>("Grip");
    [SerializeField] private XRInputValueReader<float> triggerInput = new XRInputValueReader<float>("Trigger");

    [Tooltip("How fast the fingers follow the buttons. Full open to close per second.")]
    [SerializeField] private float fingerSpeed = 10f;

    [Tooltip("Turned off while this hand holds a grabbable object.")]
    [SerializeField] private Renderer[] hideWhileHolding;

    private float grip;
    private float trigger;

    private void OnEnable()
    {
        gripInput.EnableDirectActionIfModeUsed();
        triggerInput.EnableDirectActionIfModeUsed();
    }

    private void OnDisable()
    {
        gripInput.DisableDirectActionIfModeUsed();
        triggerInput.DisableDirectActionIfModeUsed();
    }

    private void Update()
    {
        float step = fingerSpeed * Time.unscaledDeltaTime;
        grip = Mathf.MoveTowards(grip, gripInput.ReadValue(), step);
        trigger = Mathf.MoveTowards(trigger, triggerInput.ReadValue(), step);

        animator.SetFloat(GripId, grip);
        animator.SetFloat(TriggerId, trigger);
    }

    public void OnSelectEntered(SelectEnterEventArgs args)
    {
        // plaques and buttons are also "selected", but only real grabs hide the hand
        if (args.interactableObject is XRGrabInteractable)
            SetVisible(false);
    }

    public void OnSelectExited(SelectExitEventArgs args)
    {
        if (args.interactableObject is XRGrabInteractable)
            SetVisible(true);
    }

    private void SetVisible(bool visible)
    {
        foreach (Renderer r in hideWhileHolding)
            if (r != null)
                r.enabled = visible;
    }
}
