using System.Collections.Generic;
using UnityEngine;

public class PlanarInteractionStep : SequenceStep
{
    [SerializeField] private FillCollider fillCollider;
    [SerializeField] private PlanarObjectInteractor objectInteractor;
    [SerializeField] private EndPOIType endPoiType = EndPOIType.OnCompleteButton;
    [SerializeField] private InteractorType interactorType = InteractorType.Fill;
    [SerializeField] private ActivePlane stepActivePlane = ActivePlane.Front;
    [SerializeField] private bool beginPOI = true;
    [SerializeField] private Transform poiCameraSnapPosition;
    [SerializeField] private PipetteZone stepPipetteZone;
    [SerializeField] private PipetteConfig stepPipetteConfig;
    [SerializeField] private List<PlanarObject> objectOverrides;
    [Tooltip("Pipette steps take the cap off the container the pipette goes into, so only re-capping is left to the player.")]
    [SerializeField] private bool openCapAutomatically = true;
    
    /// <summary>Where the camera goes for this close-up (null: the POI prefab's own pose).</summary>
    public Transform PoiCameraPose => beginPOI ? poiCameraSnapPosition : null;

    public enum EndPOIType{ OnFull, OnCompleteButton, NoEnd}
    public enum ActivePlane{Front, Back}
    
    public enum InteractorType
    { Fill, Pipette, Custom }

    private bool _stepStarted = false;
    private bool _stepCompleted = false;
    public override void InitializeStep()
    {
        
        bool frontPlane = stepActivePlane == ActivePlane.Front;
        
        if(beginPOI) objectInteractor.BeginPOI(frontPlane, poiCameraSnapPosition);
        else
        {
            objectInteractor.SetActivePlane(frontPlane);
        }
        
        if (interactorType == InteractorType.Pipette)
        {
            stepPipetteZone.SetPippeteConfig(stepPipetteConfig);
            if (openCapAutomatically)
            {
                var capHandler = stepPipetteZone.GetComponentInParent<CapHandler>();
                if (capHandler != null) capHandler.OpenCap();
            }
        }

        if (objectOverrides.Count > 0)
        {
            objectInteractor.SetPlanarObjectOverrides(objectOverrides);
        }
        
        AddStepListener();
        

        _stepStarted = true;
    }

    public override void StepUpdate()
    {
        //Debug.Log("PlanarPourStep updating.");
    }

    public override void StepFixedUpdate()
    {
        //Debug.Log("PlanarPourStep fixed updating.");
    }

    public override void Cleanup()
    {
        RemoveStepListener();
        UIEvents.FloatingPanelContinueButtonPressed.RemoveListener(objectInteractor.EndPOI);
    }

    private void AddStepListener()
    {
        switch (interactorType)
        {
            case(InteractorType.Fill):
                PlayerEvents.PlayerFilledCollider.AddListener(CheckFilled);
                break;
            case(InteractorType.Pipette):
                PlayerEvents.PlayerPipetted.AddListener(CheckPipette);
                break;
        }

        // NOTE: This sometimes leads to a race condition where it is invoked from continuebuttonpressed prior to poi starting. If behavior isn't fixed, delay this w/co routine
        switch (endPoiType)
        {
            case(EndPOIType.OnCompleteButton):
                UIEvents.FloatingPanelContinueButtonPressed.AddListener(objectInteractor.EndPOI);
                break;
            default:
                break;
        }
        
        
    }

    private void RemoveStepListener()
    {
        switch (interactorType)
        {
            case(InteractorType.Fill):
                PlayerEvents.PlayerFilledCollider.RemoveListener(CheckFilled);
                break;
            case(InteractorType.Pipette):
                PlayerEvents.PlayerPipetted.RemoveListener(CheckPipette);
                break;
        }
        
        switch (endPoiType)
        {
            case(EndPOIType.OnCompleteButton):
                UIEvents.FloatingPanelContinueButtonPressed.RemoveListener(objectInteractor.EndPOI);
                break;
            default:
                break;
        }
    }

    // single fill
    private void CheckFilled(FillCollider fillCol)
    {
        if (fillCol == fillCollider)
        {
            if(endPoiType == EndPOIType.OnFull)
                objectInteractor.EndPOI();
            CompleteStep();
        }
        else
        {
            Debug.LogWarning("Filled collider that was not relevant to current step, this may be unaccounted for!");
        }
    }
    
    
    // single interact
    private void CheckPipette(GameObject pipette, PipetteZone pipetteZone)
    {
        Debug.Log($"Checking Pipette {pipette.name} and zone: {pipetteZone}");
        if (stepPipetteConfig.AuthorizedPipette == pipette && stepPipetteZone == pipetteZone)
        {
            if(endPoiType == EndPOIType.OnFull)
                objectInteractor.EndPOI();
            CompleteStep();
        }
    }
    
    // multi interact etc

    public void CompleteStepAndEndPOI()
    {
        if (!_stepStarted) return;
        if (_stepCompleted) return;
        Debug.Log("Manually Ending POI Via CompleteStepAndEndPOI");
        objectInteractor.EndPOI();
        CompleteStep();
        _stepCompleted = true;
    }
    
}