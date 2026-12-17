using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Study-mode switches applied to a lab when it loads during a study run (StudyManager calls Apply).
/// Outside a study run (a lab opened from the debug lab list or straight from the editor) nothing here changes the lab.
///  - Skip QuestionSteps, so in-lab quizzes don't rehearse the procedure.
///  - Unguided replay: no instruction text, arrows, highlights, object names or hover outlines (SequenceStep.GuidanceOff).
/// Lab chaining is handled by StudyManager.RedirectScene.
/// </summary>
public static class StudyModeSettings
{
    public static bool GuidanceOff
    {
        get => SequenceStep.GuidanceOff;
        set => SequenceStep.GuidanceOff = value;
    }

    public static void Apply(SceneSequenceManager sequence, bool skipQuestionSteps, bool guidanceOff)
    {
        GuidanceOff = guidanceOff;

        if (sequence != null && skipQuestionSteps)
        {
            var questions = new List<SequenceStep>();
            foreach (SequenceStep step in sequence.Steps)
                if (step is QuestionStep) questions.Add(step);

            foreach (SequenceStep step in questions)
                sequence.RemoveStep(step);

            if (questions.Count > 0)
                Debug.Log($"[Study] Skipping {questions.Count} question step(s) in study mode.");
        }

        if (!guidanceOff) return;

        foreach (var outlines in Object.FindObjectsByType<GrabbableOutlineManager>(FindObjectsSortMode.None))
            outlines.enabled = false;

        foreach (var options in Object.FindObjectsByType<GlobalOptions>(FindObjectsSortMode.None))
        {
            options.ArrowGuidance = false;
            options.ShowNamesOnHover = false;
        }
    }

    /// <summary>Back to normal guidance, for any scene that isn't an unguided replay.</summary>
    public static void Reset()
    {
        GuidanceOff = false;
    }
}
