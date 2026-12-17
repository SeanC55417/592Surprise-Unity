using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Video;

public abstract class SequenceStep : MonoBehaviour
{
    protected SceneSequenceManager sceneSequenceManager => SceneSequenceManager.Current;

    [Header("Settings")]
    public PlatformType platformType = PlatformType.Both;

    [Header("Sequence Grabbable Objects")] 
    public List<GrabbableObject> SequenceGrabbableObjects = new();
    public bool RestrictedKinematicOnStart = false;
    
    
    [Header("UI Panel")]
    public TextPanel.PanelType panelType;
    public Transform UIAnchorPos;
    [SerializeField] public float PanelScale = 1;
    [SerializeField] public Transform PanelRotationReference;
    [HideInInspector] public bool Initialized;
    [HideInInspector] public bool Complete;

    [Header("Instruction")]
    public string SequenceStepName = "[NAME]";
    [Multiline(10)] public string SequenceInstruction = "[INSTRUCTION_TEXT]";
    [Multiline(10)] public string SequenceCompleteText = "[COMPLETE_TEXT]";

    [Header("Video Panel")]
    [SerializeField] private VideoClip videoClip;

    //TODO: Move down into QuestionStep.cs to remove bloat from parent class
    [Header("Question Panel")]
    [SerializeField] string question;
    [SerializeField] string option0;
    [SerializeField] string option1;
    [SerializeField] string option2;
    [SerializeField] string option3;
    [SerializeField] int answerIndex;
    [SerializeField] private bool freeFormAnswer; 
    [SerializeField] private string questionIdOverride;
    
 

    [Header("Sequencing")] 
    [Tooltip("This is only used if CompleteType is WaitAndAutoComplete")]
    [SerializeField] public float timeToWait = 2.0f;
    [SerializeField] private CompleteType completeType = CompleteType.WaitAndAutoComplete;

    [Header("Player Visual Guidance")]
    [Tooltip("NOTE: This expects a material with a _HighlightAmount parameter.")]
    [SerializeField] private bool highlightObjects;
    [SerializeField] private List<MeshRenderer> objectMaterialsToHighlight = new();
    [SerializeField] private bool showSequenceGrabbableObjectNames;
    [SerializeField] private bool moveGrabbableObjectsAutomatically;// Cut out
    [SerializeField] private bool displayArrowsAfterStepComplete = false;
    [SerializeField] private ArrowPointerData arrowPointerData = new();
    [SerializeField] private ArrowPointerDisableCriteria arrowPointerDisableCriteria;
    [SerializeField] private ArrowPointerEnableCriteria arrowPointerEnableCriteria;
    [SerializeField] private ArrowPointerMoveCriteria arrowPointerMoveCriteria;

    [Header("Player Assistance")] 
    [SerializeField] private List<AssistedObjectMovementData> assistedObjectMovementDatas = new();
    [SerializeField] private bool allowForAutoMovementAndCompletion = true;
    [SerializeField] private bool displayAlternateGuidedText;

    [SerializeField]
    [Tooltip(
        "Check to place the alternate guided text as the completion text for backwards compat of some previously created steps")]
    private bool displayAlternateTextAsCompletionText;
    [Multiline(10)] public string SequenceAlternateInstruction = "[INSTRUCTION_TEXT]";
    
    
    [Header("Animation")]
    public bool playAnimationOnStart;
    public bool playAnimationOnComplete;
    public Animator startAnimator;
    public Animator completeAnimator;
    public string startAnimationStateString;
    public string completeAnimationStateString;

    [Header("Audio")] 
    public AudioSource audioSource;
    public bool playAudioOnInitialize;
    public AudioClip initializeAudioClip;
    public bool playAudioOnComplete;
    public AudioClip completeAudioClip;

    [Header("Enable/Disable Objects")]
    [SerializeField] private List<GameObject> ObjectsToEnableOnStart = new();
    [SerializeField] private List<GameObject> ObjectsToDisableOnComplete = new();

    [Header("Step-Specific Events")]
    public UnityEvent StepStartEvent = new();
    public UnityEvent StepCompleteEvent = new();

    /// <summary>
    /// Unguided replay (set by StudyModeSettings): instruction text, arrows, highlights and object names are hidden,
    /// so the player has to recall each step. Steps still complete on the same actions.
    /// </summary>
    public static bool GuidanceOff;
    public const string GuidanceOffTitle = "Replay from memory";
    public const string GuidanceOffText = "Carry out the next step of the procedure.";

    private static string Shown(string text) => GuidanceOff ? GuidanceOffText : text;

    public enum PlatformType
    {
        Both,
        VrOnly,
        PcOnly
    };

    public enum CompleteType
    {
        WaitAndAutoComplete,
        ContinueButton,
        Instant
    };

    // Called when the step is initialized
    public abstract void InitializeStep();
    public abstract void StepUpdate();
    public abstract void StepFixedUpdate();
    public abstract void Cleanup();

    private void OnValidate()
    {
        if (!Application.isPlaying && gameObject.scene.name != null)
        {
            if (UIAnchorPos == null && transform.childCount > 0)
            {
                Transform firstChild = transform.GetChild(0);
                if (firstChild.name == "UIAnchorPoint")
                {
                    UIAnchorPos = firstChild;
                }
            }
        }
    }


    private void ToggleObjectNames(bool value)
    {
        if(SequenceGrabbableObjects.Count > 0)
        {
            foreach (GrabbableObject go in SequenceGrabbableObjects)
            {
                go.ToggleNameText(value);
            }
        }
        
    }

    public void Initialize()
    {
        // Hacky bug fix, potentially handle with event
        PlayerGuidanceManager.Instance.CurrentStepComplete = false;
        UIEvents.ScaleFloatingPanelTo.Invoke(PanelScale);
        

        foreach (GameObject obj in ObjectsToEnableOnStart)
        {
            obj.SetActive(true);
        }

        if (playAnimationOnStart)
        {
            startAnimator.Play(startAnimationStateString);
        }

        if (playAudioOnInitialize)
        {
            audioSource.clip = initializeAudioClip;
            audioSource.Play();
        }

        if (highlightObjects && !GuidanceOff)
        {
            foreach (MeshRenderer mr in objectMaterialsToHighlight)
            {
                mr.material.SetFloat("_HighlightAmount", 1);
            }
        }

        ToggleObjectNames(showSequenceGrabbableObjectNames && !GuidanceOff);
        
        if (!GuidanceOff) PlayerEvents.SetArrowPointer.Invoke(arrowPointerData);
        PlayerEvents.SetArrowPointerToggleCriteria.Invoke(arrowPointerEnableCriteria, arrowPointerDisableCriteria, arrowPointerMoveCriteria);

        bool assistedAutoComplete = false;
        
        if (GlobalOptions.Instance.AssistedObjectMovement)
        {
            if (assistedObjectMovementDatas.Count > 0 && allowForAutoMovementAndCompletion)
            {
                foreach (AssistedObjectMovementData aom in assistedObjectMovementDatas)
                {
                    aom.gameObject.transform.position = aom.moveToTransform.position;
                    if (aom.kinematicOnMove)
                    {
                        var aomrb = aom.gameObject.GetComponent<Rigidbody>();
                        aomrb.isKinematic = true;
                    }
                }

                assistedAutoComplete = true;
            }
        }
        
        UIEvents.MoveFloatingPanelTo.Invoke(UIAnchorPos.position);
        UIEvents.RotateFloatingPanelTo.Invoke(UIAnchorPos.rotation.eulerAngles);
        UIEvents.SetCardType.Invoke(panelType);
        
        
        switch (panelType){
            case TextPanel.PanelType.Instruction:
                UIEvents.SetFloatingPanelTitle.Invoke(GuidanceOff ? GuidanceOffTitle : SequenceStepName);
                string textToSet;
                // string completionTextToSet;
                if (GlobalOptions.Instance.AssistedObjectMovement)
                {
                    Debug.Log("Setting Alternate Instruction Text");
                    textToSet = displayAlternateGuidedText ? SequenceAlternateInstruction : SequenceInstruction;

                }
                else
                    textToSet = SequenceInstruction;
                UIEvents.SetFloatingInstructionText.Invoke(Shown(textToSet));
                break;
            case TextPanel.PanelType.Video:
                UIEvents.SetFloatingVideoTitle.Invoke(SequenceStepName);
                // UIEvents.SetFloatingVideoText.Invoke(SequenceInstruction);
                UIEvents.SetVideoClip.Invoke(videoClip);
                UIEvents.PlayVideo.Invoke(true);
                UIEvents.SetActiveFloatingPanelContinueButton.Invoke(true);
                UIEvents.FloatingPanelContinueButtonPressed.AddListener(CompleteLogic);
                break;
            case TextPanel.PanelType.Question:
                UIEvents.SetFullQuestion.Invoke(question, new string[] {option0, option1, option2, option3}, answerIndex, freeFormAnswer);
                UIEvents.QuestionAnswered.AddListener(OnQuestionAnswered);
                UIEvents.QuestionComplete.AddListener(CompleteStep);
                break;
        }

        StepStartEvent.Invoke();

        InitializeStep();
        Initialized = true;
        
        if (assistedAutoComplete) CompleteStep();
        
    }

    public void CompleteStep()
    {
        if (platformType != sceneSequenceManager.platform && platformType != PlatformType.Both) return;
        if (!Initialized) return;
        if (Complete) return;

        Initialized = false;
        Complete = true;
        
        if(!displayArrowsAfterStepComplete)
            PlayerGuidanceManager.Instance.CurrentStepComplete = true;

        if (highlightObjects)
        {
            foreach (MeshRenderer mr in objectMaterialsToHighlight)
            {
                mr.material.SetFloat("_HighlightAmount", 0);
            }
        }

        if (showSequenceGrabbableObjectNames)
        {
            ToggleObjectNames(false);
        }
        switch (panelType)
        {
            case TextPanel.PanelType.Instruction:
                switch (completeType)
                {
                    case CompleteType.WaitAndAutoComplete:
                        UIEvents.SetFloatingInstructionText.Invoke(Shown(SequenceCompleteText));
                        StartCoroutine(WaitAndComplete(timeToWait));
                        break;
                    case CompleteType.Instant:
                        UIEvents.SetFloatingInstructionText.Invoke(Shown(SequenceCompleteText));
                        CompleteLogic();
                        break;
                    case CompleteType.ContinueButton:
                        if(displayAlternateTextAsCompletionText && moveGrabbableObjectsAutomatically)
                        {
                            Debug.Log("Setting alt text?");
                            UIEvents.SetFloatingInstructionText.Invoke(Shown(SequenceAlternateInstruction));
                        } 
                        else
                        {
                            Debug.Log("Setting completion text");
                            UIEvents.SetFloatingInstructionText.Invoke(Shown(SequenceCompleteText));
                        }
                        UIEvents.SetActiveFloatingPanelContinueButton.Invoke(true);
                        UIEvents.FloatingPanelContinueButtonPressed.AddListener(CompleteLogic);
                        
                        break;
                }
                break;
            case TextPanel.PanelType.Video:
                CompleteLogic();
            break;
            case TextPanel.PanelType.Question:
                switch (completeType)
                {
                    case CompleteType.WaitAndAutoComplete:
                        StartCoroutine(WaitAndComplete(timeToWait));
                        break;
                    default:
                        CompleteLogic();
                        break;
                }
            break;
        }

    }

    private void CompleteLogic()
    {
        switch (panelType)
        {
            case TextPanel.PanelType.Instruction:
                UIEvents.FloatingPanelContinueButtonPressed.RemoveListener(CompleteLogic);
                UIEvents.SetActiveFloatingPanelContinueButton.Invoke(false);
            break;
            case TextPanel.PanelType.Video:
                UIEvents.PlayVideo.Invoke(false);
                UIEvents.FloatingPanelContinueButtonPressed.RemoveListener(CompleteLogic);
                UIEvents.SetActiveFloatingPanelContinueButton.Invoke(false);
            break;
            case TextPanel.PanelType.Question:
                UIEvents.QuestionComplete.RemoveListener(CompleteStep);
                UIEvents.QuestionAnswered.RemoveListener(OnQuestionAnswered);
            break;
        }

        StepCompleteEvent.Invoke();

        if (sceneSequenceManager != null)
        {
            foreach (GameObject obj in ObjectsToDisableOnComplete)
            {
                obj.SetActive(false);
            }

            if (playAnimationOnComplete)
            {
                completeAnimator.Play(completeAnimationStateString);
            }

            if (playAudioOnComplete)
            {
                audioSource.clip = completeAudioClip;
                audioSource.Play();
            }

            sceneSequenceManager.OnStepCompleted(this);
        }
        else
        {
            Debug.LogError("SceneSequenceManager is missing! Step completion cannot be processed.");
        }
    }

    public virtual void PostInstruction(string msg)
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.UpdateMainText(msg);
        }
        else
        {
            Debug.LogError($"UIManager is missing! Cannot post instruction: {msg}");
        }
    }

    private IEnumerator WaitAndComplete(float time)
    {
        yield return new WaitForSecondsRealtime(time);
        CompleteLogic();
    }

    private void OnQuestionAnswered(bool correct, int incorrectAttempts)
    {
        // Results recording lived in the original project's login/session system, which is not part of this project.
    }
}
