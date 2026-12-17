using System;
using UnityEngine;

public class SnapObjectToZoneStep : SequenceStep
{
    [Header("Snap Object/Zone References")]
    [SerializeField] private GameObject objectToSnap;
    [SerializeField] private SnapZoneNew zoneToSnapTo;
    [SerializeField] private bool keepZoneActiveAfterStep = true;
    [SerializeField] private bool disableCanGrabOnSnap = false;
    [SerializeField] private bool disableCanEquipOnSnap = false;
    public override void InitializeStep()
    {
        zoneToSnapTo.SnapZoneActive = true;
        // CheckSnapped(objectToSnap, zoneToSnapTo);  // Initial check in case the object is already snapped
        PlayerEvents.PlayerSnappedObject.AddListener(CheckSnapped);
    }

    public override void StepUpdate()
    {
        if (Initialized && !Complete && zoneToSnapTo.SnappedObject &&
            zoneToSnapTo.SnappedObject.gameObject == objectToSnap)
            CheckSnapped(objectToSnap, zoneToSnapTo);
    }

    public override void StepFixedUpdate()
    {
        
    }

    public override void Cleanup()
    {
        zoneToSnapTo.SnapZoneActive = keepZoneActiveAfterStep;
        PlayerEvents.PlayerSnappedObject.RemoveListener(CheckSnapped);
    }

    private void CheckSnapped(GameObject snappedObject, SnapZoneNew snappedZone)
    {
        if (snappedObject == objectToSnap && snappedZone == zoneToSnapTo)
        {
            
            if(disableCanGrabOnSnap) objectToSnap.GetComponent<GrabbableObject>().canGrab = false;
            if(disableCanEquipOnSnap) objectToSnap.GetComponent<GrabbableObject>().canEquip = false;

            Debug.Log($"Object {objectToSnap.name} snapped to zone {zoneToSnapTo.name} CAN GRAB: {objectToSnap.GetComponent<GrabbableObject>().canGrab}");
            CompleteStep();
        }
            
    }
}
