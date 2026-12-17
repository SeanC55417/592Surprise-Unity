using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// A clickable machine part (valve wheel, gauge, button...). Each binding names the step it belongs to, so the
/// same part can do different things in different steps and does nothing outside them.
/// Needs a non-trigger collider on the same GameObject; PlayerController clicks anything implementing IClickable.
/// </summary>
public class StepClickTarget : MonoBehaviour, IClickable
{
    [System.Serializable]
    public class Binding
    {
        public SequenceStep step;
        public UnityEvent onClick = new();
    }

    public List<Binding> bindings = new();

    /// <summary>
    /// The target a click on this part acts through in the current step: this one if it has a binding for the step,
    /// else the nearest clickable part it sits in that does, else a clickable part inside it that does (the multimeter
    /// dial and its second-turn pivot share one spot, so the ray can land on either), else null.
    /// </summary>
    public StepClickTarget ActiveForCurrentStep()
    {
        SequenceStep current = SceneSequenceManager.Current != null ? SceneSequenceManager.Current.CurrentStep : null;
        if (current == null) return null;
        for (StepClickTarget t = this; t != null;
             t = t.transform.parent != null ? t.transform.parent.GetComponentInParent<StepClickTarget>() : null)
            if (t.HasBinding(current)) return t;
        foreach (StepClickTarget inner in GetComponentsInChildren<StepClickTarget>())
            if (inner != this && inner.HasBinding(current)) return inner;
        // Two parts of one device side by side (the bulb's bladder and its valve): the larger one's box can cover the
        // smaller, so a click on it goes to the overlapping part that has something to do in this step.
        if (transform.parent != null && TryGetComponent(out Collider mine))
            foreach (StepClickTarget other in transform.parent.GetComponentsInChildren<StepClickTarget>())
                if (other != this && other.HasBinding(current) && other.TryGetComponent(out Collider theirs) &&
                    theirs.enabled && mine.bounds.Intersects(theirs.bounds))
                    return other;
        return null;
    }

    private bool HasBinding(SequenceStep step)
    {
        foreach (Binding b in bindings)
            if (b.step == step) return true;
        return false;
    }

    /// <summary>True when a click on this collider is meant for a step click target right now (not a grab).</summary>
    public static bool WantsClick(Collider c) =>
        c != null && c.TryGetComponent(out StepClickTarget t) && t.ActiveForCurrentStep() != null;

    public void Click()
    {
        SceneSequenceManager sequence = SceneSequenceManager.Current;
        if (sequence == null || sequence.CurrentStep == null) return;

        // One click acts for one step: if a binding completes the step, the next step's binding on the same object
        // must wait for its own click.
        SequenceStep current = sequence.CurrentStep;
        StepClickTarget target = ActiveForCurrentStep();
        if (target == null) return;
        foreach (Binding binding in target.bindings)
            if (binding.step == current) binding.onClick.Invoke();
    }
}
