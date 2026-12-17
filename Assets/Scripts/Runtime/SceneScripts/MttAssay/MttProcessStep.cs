using UnityEngine;

/// <summary>Uses the normal sequence UI while a machine runs, including a quiz during plating.</summary>
public class MttProcessStep : SequenceStep
{
    public enum Completion { WhenStarted, WhenFinished, WaitForPreviousRun }
    public MttMachineProcess machine;
    public MttMachineProcess.Operation operation;
    public Completion completion;
    [Tooltip("Start the run as soon as the step begins, for machines without a Run button.")]
    public bool startAutomatically;

    public override void InitializeStep()
    {
        if (completion == Completion.WaitForPreviousRun) return;
        machine.Arm(operation);
        if (startAutomatically) machine.StartRun();
    }

    public override void StepUpdate()
    {
        if (!Initialized || Complete) return;
        if (completion == Completion.WhenStarted ? machine.HasStarted : machine.IsComplete)
            CompleteStep();
    }
    public override void StepFixedUpdate() { }
    public override void Cleanup() { }
}
