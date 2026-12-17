using UnityEngine;
using UnityEngine.Events;

public class QuestionStep : SequenceStep
{

    [SerializeField] private UnityEvent FreeFormIndex1Event = new();
    [SerializeField] private UnityEvent FreeFormIndex2Event = new();
    [SerializeField] private UnityEvent FreeFormIndex3Event = new();
    [SerializeField] private UnityEvent FreeFormIndex4Event = new();

    [SerializeField] private bool overrideQuestionRect = false;
    [SerializeField] private Vector3 overrideQuestionRectPos;
    [SerializeField] private Vector2 overrideQuestionRectDims;
    private Vector3 _defaultQuestionRectPos = new Vector3(0f, 68.6f, 0f);
    private Vector2 _defaultQuestionRectDims = new Vector2(300, 50);
    
    public override void InitializeStep()
    {
        UIEvents.FreeFormQuestion.AddListener(ProcessFreeFormQuestion);
        if(overrideQuestionRect)
            UIEvents.ChangeQuestionContentRect.Invoke(overrideQuestionRectPos, overrideQuestionRectDims);
    }

    public override void StepFixedUpdate()
    {

    }

    public override void StepUpdate()
    {
        
    }

    public override void Cleanup()
    {
        UIEvents.FreeFormQuestion.RemoveListener(ProcessFreeFormQuestion);
        if(overrideQuestionRect)
            UIEvents.ChangeQuestionContentRect.Invoke(_defaultQuestionRectPos, _defaultQuestionRectDims);
    }

    public void ProcessFreeFormQuestion(int value)
    {
        switch (value)
        {
            case(0):
                FreeFormIndex1Event.Invoke();
                return;
            case(1):
                FreeFormIndex2Event.Invoke();
                return;
            case(2):
                FreeFormIndex3Event.Invoke();
                return;
            case(3):
                FreeFormIndex4Event.Invoke();
                return;
            default:
                Debug.LogError("Unaccounted for freeform answer");
                break;
        }
    }

}