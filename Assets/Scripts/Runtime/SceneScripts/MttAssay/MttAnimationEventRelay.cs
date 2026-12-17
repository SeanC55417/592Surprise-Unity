using UnityEngine;

/// <summary>
/// Sits on the plate prepper's Animator so Animation Events named Aspirate and Dispense reach the
/// MttMachineProcess components on its parents. Added at runtime by MttMachineProcess.
/// </summary>
public class MttAnimationEventRelay : MonoBehaviour
{
    public void Aspirate()
    {
        foreach (var process in GetComponentsInParent<MttMachineProcess>()) process.Aspirate();
    }

    public void Dispense()
    {
        foreach (var process in GetComponentsInParent<MttMachineProcess>()) process.Dispense();
    }
}
