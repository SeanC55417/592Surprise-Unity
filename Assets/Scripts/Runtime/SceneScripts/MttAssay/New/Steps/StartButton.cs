public class StartButton : SequenceStep
{
    public override void StepFixedUpdate()
    {
        throw new System.NotImplementedException();
    }

    public override void Cleanup()
    {
        gameObject.SetActive(false);
    }

    public override void InitializeStep()
    {
        PostInstruction("Welcome to the MTT Assay Lab!\nClick START to begin");
        UIManager.Instance.AddUIClickFunctions(gameObject, CompleteStep);
    }

    public override void StepUpdate()
    {
        throw new System.NotImplementedException();
    }
}
