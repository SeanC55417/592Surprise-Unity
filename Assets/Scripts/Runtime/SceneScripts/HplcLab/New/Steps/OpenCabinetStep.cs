using UnityEngine;

public class OpenCabinetStep : SequenceStep
{
    [SerializeField] GameObject LeftDoor;
    [SerializeField] GameObject RightDoor;
    [SerializeField] Transform CabinetPanelLocation;

    public override void StepFixedUpdate()
    {
        throw new System.NotImplementedException();
    }

    public override void Cleanup()
    {

    }

    public override void InitializeStep()
    {
        PostInstruction("Open the flammable solvent cabinet to obtain your mobile");
        
        UIManager.Instance.AddUIClickFunctions(LeftDoor, CompleteStep);
        UIManager.Instance.AddUIClickFunctions(RightDoor, CompleteStep);
        UIManager.Instance.MovePanel(CabinetPanelLocation);
    }

    public override void StepUpdate()
    {
        throw new System.NotImplementedException();
    }
}
