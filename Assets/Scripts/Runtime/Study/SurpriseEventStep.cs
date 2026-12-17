using System.Collections;
using UnityEngine;

/// <summary>
/// The event boundary: sits right after the step the player triggers. If this lab is a surprise lab for the
/// participant's group, the surprise plays; either way the step holds for the same time, then completes,
/// so routine and surprise runs differ only in what is shown.
/// Place it in a sequence by hand, or let StudyManager insert it from StudyConfig.
/// </summary>
public class SurpriseEventStep : SequenceStep
{
    [Header("Surprise")]
    [SerializeField] private SurpriseAnimation surprise;
    [SerializeField] private float holdSeconds = 3f;

    public bool SurprisePlayed { get; private set; }

    /// <summary>Copies the trigger step's panel so the player sees no change while the step holds.</summary>
    public void Configure(SequenceStep trigger, SurpriseAnimation target, float seconds)
    {
        platformType = PlatformType.Both;
        panelType = TextPanel.PanelType.Instruction;
        UIAnchorPos = trigger.UIAnchorPos;
        PanelScale = trigger.PanelScale;
        PanelRotationReference = trigger.PanelRotationReference;
        SequenceStepName = trigger.SequenceStepName;

        string text = string.IsNullOrWhiteSpace(trigger.SequenceCompleteText) || trigger.SequenceCompleteText == "[COMPLETE_TEXT]"
            ? trigger.SequenceInstruction
            : trigger.SequenceCompleteText;
        SequenceInstruction = text;
        SequenceCompleteText = text;
        timeToWait = 0f;

        surprise = target;
        holdSeconds = seconds;
    }

    public override void InitializeStep()
    {
        StartCoroutine(Hold());
    }

    private IEnumerator Hold()
    {
        SurprisePlayed = StudyManager.Instance != null && StudyManager.Instance.IsSurpriseOnForActiveLab();

        StudyLogger.EventStarted(SurprisePlayed);
        if (SurprisePlayed)
        {
            if (surprise != null) surprise.Play(holdSeconds);
            else Debug.LogWarning($"{name}: surprise is on but no SurpriseAnimation is assigned.");
        }

        yield return new WaitForSecondsRealtime(holdSeconds);

        StudyLogger.EventEnded();
        CompleteStep();
    }

    public override void StepUpdate()
    {
    }

    public override void StepFixedUpdate()
    {
    }

    public override void Cleanup()
    {
    }
}
