using UnityEngine;

public class EquipActionStep : SequenceStep
{

    [Header("Equip Action")]
    [SerializeField] private EquipAction equipAction;
    [SerializeField] private GameObject targetObject;

    public override void InitializeStep()
    {
        if (equipAction == null)
        {
            Debug.LogError($"Variable: equipAction == null! on {gameObject.name}");
        }

        if (targetObject == null)
        {
            Debug.LogError($"Variable: targetObject == null!on {gameObject.name}");
        }

        // Debug.Log("EquipAction initialized");
        equipAction.EnableActionObject(targetObject);
        PlayerEvents.PlayerEquipAction.AddListener(CheckEquipAction);
    }
    
    public override void StepFixedUpdate()
    {

    }

    public override void StepUpdate()
    {
        
    }
    
    public override void Cleanup()
    {
        equipAction.SetActionObjectActive(targetObject, false);
        PlayerEvents.PlayerEquipAction.RemoveListener(CheckEquipAction);
    }

    public void CheckEquipAction(EquipAction equipActionUse, GameObject gameObject)
    {
        if (equipActionUse == equipAction && gameObject == targetObject) 
            CompleteStep();
    }

}
