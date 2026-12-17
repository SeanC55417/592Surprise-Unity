using System.Collections.Generic;
using UnityEngine;

public class MultiSnapObjectToZoneStep : SequenceStep
{
    [Header("Snap Object/Zone References")]
    public List<SnapZonePair> snaps;

    [SerializeField] private bool disableGrabOnSnap = false;
    public override void InitializeStep()
    {
        foreach (SnapZonePair sn in snaps)
        {
            sn.snapZone.SnapZoneActive = true;
        }

        PlayerEvents.PlayerSnappedObject.AddListener(CheckSnapped);
    }

    public override void StepUpdate()
    {
        if (!Initialized || Complete || snaps == null || snaps.Count == 0) return;
        foreach (var pair in snaps)
            if (!pair.snapZone.SnappedObject || pair.snapZone.SnappedObject.gameObject != pair.objectToSnap)
                return;
        CompleteStep();
    }

    public override void StepFixedUpdate()
    {
        
    }

    public override void Cleanup()
    {
        //zoneToSnapTo.SnapZoneActive = keepZoneActiveAfterStep;
        PlayerEvents.PlayerSnappedObject.RemoveListener(CheckSnapped);
    }

    private void CheckSnapped(GameObject snappedObject, SnapZoneNew snappedZone)
    {
        foreach (SnapZonePair sn in snaps)
        {
            if (snappedObject == sn.objectToSnap && snappedZone == sn.snapZone)
            {
                if (disableGrabOnSnap)
                {
                    snappedObject.GetComponent<GrabbableObject>().canGrab = false;
                }
            }
        }

        // StepUpdate checks distinct occupied zones, including items placed before initialization.
            
    }
}

[System.Serializable]
public class SnapZonePair
{
    public GameObject objectToSnap;
    public SnapZoneNew snapZone;
}
