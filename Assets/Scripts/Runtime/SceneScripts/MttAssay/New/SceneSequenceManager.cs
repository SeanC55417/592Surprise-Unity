using UnityEngine;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Events;
using UnityEngine.XR.Management;
//

public class SceneSequenceManager : MonoBehaviour
{
    public static SceneSequenceManager Current { get; private set; }

    // Study hooks: fired as each step starts/finishes and when the whole sequence is done.
    public static event Action<SequenceStep> StepStarted;
    public static event Action<SequenceStep> StepCompleted;
    public static event Action SequenceFinished;
    [SerializeField] private List<SequenceStep> steps;
    [SerializeField] private List<SequenceStep> devStepsAutoComplete;
    [SerializeField] private UnityEvent EventOnComplete;
    [SerializeField] private bool endSessionOnModuleComplete = false;

    private int currentStepIndex = 0;
    private SequenceStep _curStep;
    public SequenceStep CurrentStep => _curStep;
    public IReadOnlyList<SequenceStep> Steps => steps;
    private bool _sequenceStarted;

    [HideInInspector] public SequenceStep.PlatformType platform;

    private void Awake()
    {
        if (Current != null && Current != this)
        {
            Debug.LogWarning("Multiple SceneSequenceManagers in scene. Overwriting reference.");
        }

        Current = this;
        platform = XRGeneralSettings.Instance?.Manager?.activeLoader ? SequenceStep.PlatformType.VrOnly : SequenceStep.PlatformType.PcOnly;
    }

    private IEnumerator Start()
    {
        steps = GetPlatformFilteredSteps(steps);
        devStepsAutoComplete = GetPlatformFilteredSteps(devStepsAutoComplete);
        
        yield return new WaitForSeconds(1.0f);

        PlayerEvents.SetPlayerCanMove.Invoke(true);

        StartNextStep();
    }

    private void Update()
    {
        if (_sequenceStarted)
            _curStep.StepUpdate();
    }

    private void FixedUpdate()
    {
        if (_sequenceStarted)
            _curStep.StepFixedUpdate();
    }

    private List<SequenceStep> GetPlatformFilteredSteps(List<SequenceStep> inputSteps, bool? platformOverride = null)
    {
        bool isVR = platformOverride ?? GameManager.Instance.IsVR;

        // A deleted step leaves an empty slot in the list; skip it instead of throwing, since an
        // exception here stops Start before the player is allowed to move or look around.
        int missing = inputSteps.FindAll(step => step == null).Count;
        if (missing > 0)
            Debug.LogWarning($"{name}: {missing} empty step slot(s) in the sequence list were skipped.");

        return inputSteps.FindAll(step => step != null && (
            (isVR && step.platformType != SequenceStep.PlatformType.PcOnly) ||
            (!isVR && step.platformType != SequenceStep.PlatformType.VrOnly))
        );
    }

    /// <summary>
    /// Inserts a step right after another one. Only valid before that position is reached,
    /// e.g. from a sceneLoaded callback, which runs before Start.
    /// </summary>
    public bool InsertStepAfter(SequenceStep anchor, SequenceStep newStep)
    {
        int index = steps.IndexOf(anchor);
        if (index < 0 || index < currentStepIndex) return false;

        steps.Insert(index + 1, newStep);
        return true;
    }

    /// <summary>Takes a step out of the sequence. Only valid before that position is reached (same as InsertStepAfter).</summary>
    public bool RemoveStep(SequenceStep step)
    {
        int index = steps.IndexOf(step);
        if (index < 0 || index < currentStepIndex || (_sequenceStarted && index == currentStepIndex)) return false;

        steps.RemoveAt(index);
        return true;
    }

    public void SkipToNextStep()
    {
        if (!_sequenceStarted) return;
        Debug.Log($"Skipping Step: {steps[currentStepIndex].name}");

        SequenceStep step = steps[currentStepIndex];
        step.CompleteStep();
        OnStepCompleted(step);
    }

    private void StartNextStep()
    {
        if (steps == null || steps.Count == 0)
        {
            Debug.LogWarning("No sequence steps assigned!");
            return;
        }

        if (currentStepIndex < steps.Count)
        {
            if (GlobalOptions.Instance.RestrictiveGrabbing) ToggleSequenceGrabbables(false, false);  // From (false, true): Why would non-grabbable obj be true kinematic?
            _curStep = steps[currentStepIndex];
            _curStep.Initialize();
            _curStep.Initialized = true;

            Debug.Log($"Starting step: {_curStep.name}");
            _sequenceStarted = true;
            StepStarted?.Invoke(_curStep);
            if (GlobalOptions.Instance.RestrictiveGrabbing) ToggleSequenceGrabbables(true, _curStep.RestrictedKinematicOnStart);
        }
        else
        {
            Debug.Log("All steps completed!");
            _sequenceStarted = false;
            SequenceFinished?.Invoke();
        }
    }


    private void ToggleSequenceGrabbables(bool value, bool kinematic)
    {
        if (_curStep == null) return;
        if (_curStep.SequenceGrabbableObjects == null) return;
        
        foreach (GrabbableObject obj in _curStep.SequenceGrabbableObjects)
        {
            obj.EnableGrab(value);
            // rb is only assigned in the object's Start, which hasn't run yet for objects this step just enabled.
            var rb = obj.rb != null ? obj.rb : obj.GetComponent<Rigidbody>();
            // A loaded plate/reagent must stay seated when the previous step is locked.
            if (rb != null) rb.isKinematic = kinematic || obj.inSnapPosition;

        }
    }
    

    public void OnStepCompleted(SequenceStep step)
    {
        if (steps[currentStepIndex] == step)
        {
            Debug.Log($"Completed step: {step.name}");
            step.Cleanup();
            StepCompleted?.Invoke(step);
            currentStepIndex++;
            StartNextStep();
        }
    }


    private void OnValidate()
    {
        RefreshStepNumbers();
    }

    public void RefreshStepNumbers()
    {
        if (steps == null) return;

        Dictionary<Vector3, int> positionCounts = new();

        List<UIAnchorPoint> anchorPoints = new(FindObjectsByType<UIAnchorPoint>(FindObjectsSortMode.None));

        SequenceStep.PlatformType platformType = anchorPoints.Count > 0
            ? anchorPoints[0].GetSharedPlatformType()
            : SequenceStep.PlatformType.Both;

        List<SequenceStep> platformFilteredSteps = platformType switch
        {
            SequenceStep.PlatformType.VrOnly => GetPlatformFilteredSteps(steps, true),
            SequenceStep.PlatformType.PcOnly => GetPlatformFilteredSteps(steps, false),
            _ => steps
        };

        for (int i = 0; i < platformFilteredSteps.Count; i++)
        {
            if (platformFilteredSteps[i] == null) continue;

            UIAnchorPoint anchor = platformFilteredSteps[i].GetComponentInChildren<UIAnchorPoint>();
            if (anchor == null) continue;

            anchor.stepSequenceNumber = i + 1;

            Vector3 anchorPos = anchor.transform.position;

            if (!positionCounts.ContainsKey(anchorPos))
                positionCounts[anchorPos] = 0;

            int stackIndex = positionCounts[anchorPos]++;
            anchor.stackOffsetIndex = stackIndex;

            anchorPoints.Remove(anchor);
        }

        anchorPoints.Sort((a, b) => string.Compare(
            a.transform.parent ? a.transform.parent.name : null,
            b.transform.parent ? b.transform.parent.name : null
        ));

        foreach (UIAnchorPoint inactivePoint in anchorPoints)
        {
            Vector3 anchorPos = inactivePoint.transform.position;
            if (!positionCounts.ContainsKey(anchorPos))
                positionCounts[anchorPos] = 0;

            int stackIndex = positionCounts[anchorPos]++;
            inactivePoint.stackOffsetIndex = stackIndex;
            inactivePoint.stepSequenceNumber = 0;
        }
    }
}
