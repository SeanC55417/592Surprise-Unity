using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Study setup: the lab order every participant follows and, for each lab, where its surprise plays.
/// Lives at Resources/StudyConfig so StudyManager can load it without a scene reference.
/// </summary>
[CreateAssetMenu(fileName = "StudyConfig", menuName = "Study/Study Config")]
public class StudyConfig : ScriptableObject
{
    [Tooltip("Labs in the order participants run them. Group A gets the surprise on odd positions (1, 3, 5...), Group B on even.")]
    public List<StudyLab> labs = new();

    [Tooltip("How long the surprise step holds, with or without the surprise, so both conditions take the same time.")]
    public float defaultSurpriseSeconds = 3f;

    [Header("Study flow (Menu > Practice > labs > recall questions > unguided replay > event questions > End)")]
    public string practiceScene = "PracticeRoom";
    public string assessmentScene = "Assessment";
    public string endScene = "End";

    [Tooltip("Study runs only: take QuestionSteps out of each lab so in-lab quizzes don't rehearse the steps.")]
    public bool skipQuestionSteps = true;

    [Tooltip("How many labs are replayed without guidance after the recall questions (one surprise and one routine lab when 2).")]
    public int replayLabCount = 2;

    [Tooltip("A replay ends after this many minutes even if the player hasn't finished.")]
    public float replayMinutes = 5f;

    [Tooltip("Seconds to wait after a lab's last step before the next scene loads.")]
    public float secondsBetweenScenes = 3f;

    public StudyLab Find(string sceneName)
    {
        return labs.Find(lab => lab.sceneName == sceneName);
    }

    public int IndexOf(string sceneName)
    {
        return labs.FindIndex(lab => lab.sceneName == sceneName);
    }
}

[System.Serializable]
public class StudyLab
{
    public string sceneName;
    public string displayName;

    [Tooltip("GameObject name of the step the player triggers. The surprise step is inserted right after it, " +
             "unless the scene already has a SurpriseEventStep in its sequence.")]
    public string triggerStepName;

    [Tooltip("GameObject the surprise animates. Add a SurpriseAnimation component to it to use a Blender clip; " +
             "without one, a placeholder hop plays. More names after commas move along with it (e.g. a flask resting on it).")]
    public string surpriseTargetName;

    [Tooltip("Code-driven motion StudyManager uses when it adds the SurpriseAnimation itself (no Blender clip).")]
    public SurpriseAnimation.Motion surpriseMotion = SurpriseAnimation.Motion.Hop;

    [Tooltip("0 uses the config default.")]
    public float surpriseSeconds;
}
