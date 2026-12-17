using UnityEngine;

public class GrabObjectStep : SequenceStep
{
    [Header("Grab References")]
    [SerializeField] private GameObject _objectToGrab;
    [SerializeField] private bool allowEquip = false;
    public override void InitializeStep()
    {
        Debug.Log("GrabObjectStep initialized.");
        PlayerEvents.PlayerGrabbedObject.AddListener(CheckGrabbed);
        if (allowEquip)
        {
            PlayerEvents.PlayerEquippedObject.AddListener(CheckEquipped);
        }
    }

    public override void StepUpdate()
    {
        
    }

    public override void StepFixedUpdate()
    {
        
    }

    public override void Cleanup()
    {
        PlayerEvents.PlayerGrabbedObject.RemoveListener(CheckGrabbed);
        if (allowEquip)
        {
            PlayerEvents.PlayerEquippedObject.RemoveListener(CheckEquipped);
        }
        Debug.Log("GrabObjectStep cleaned up.");
    }

    public void CheckGrabbed(GameObject grabbedObj)
    {
        if (grabbedObj == _objectToGrab) CompleteStep();
    }

    public void CheckEquipped(GameObject equippedObj)
    {
        if (equippedObj == _objectToGrab) CompleteStep();
    }
}
