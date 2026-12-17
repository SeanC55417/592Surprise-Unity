using UnityEngine;
using UnityEngine.Events;

public class PlayerEvents : MonoBehaviour
{
    // Movement Toggles
    public static UnityEvent<bool> SetPlayerCanMove = new UnityEvent<bool>();
    
    // Player Actions Performed
    public static UnityEvent<GameObject> PlayerGrabbedObject = new UnityEvent<GameObject>();
    public static UnityEvent<GameObject> PlayerDroppedObject = new UnityEvent<GameObject>();
    public static UnityEvent<GameObject> PlayerUsedObject = new UnityEvent<GameObject>();
    public static UnityEvent<GameObject> PlayerStoppedUsingObject = new UnityEvent<GameObject>();
    public static UnityEvent<GameObject> PlayerEquippedObject = new UnityEvent<GameObject>();
    public static UnityEvent<GameObject> PlayerUnquippedObject = new UnityEvent<GameObject>();
    public static UnityEvent<EquipAction, GameObject> PlayerEquipAction = new UnityEvent<EquipAction, GameObject>();
    public static UnityEvent<GameObject, SnapZoneNew> PlayerSnappedObject = new UnityEvent<GameObject, SnapZoneNew>();
    public static UnityEvent<FillCollider> PlayerFilledCollider = new UnityEvent<FillCollider>();
    public static UnityEvent<GameObject> PlayerBrokeObject = new UnityEvent<GameObject>();
    public static UnityEvent<GameObject> PlayerObjectRepaired = new UnityEvent<GameObject>();
    public static UnityEvent<GameObject> PlayerPlanarInteractedObject = new UnityEvent<GameObject>();
    public static UnityEvent<GameObject, PipetteZone> PlayerPipetted = new UnityEvent<GameObject, PipetteZone>();
    
    // Guidance
    public static UnityEvent<bool> ShowObjectNames = new UnityEvent<bool>();
    public static UnityEvent<ArrowPointerData> SetArrowPointer = new UnityEvent<ArrowPointerData>();
    public static UnityEvent<bool> ToggleGuidanceArrow = new UnityEvent<bool>();
    public static UnityEvent<ArrowPointerEnableCriteria, ArrowPointerDisableCriteria, ArrowPointerMoveCriteria> SetArrowPointerToggleCriteria =
            new UnityEvent<ArrowPointerEnableCriteria, ArrowPointerDisableCriteria, ArrowPointerMoveCriteria>();
    public static UnityEvent<GameObject> PlayerSnappedObjectGuidance = new UnityEvent<GameObject>();
    public static UnityEvent<GameObject> PlayerClickedObject = new UnityEvent<GameObject>();


    public void PlayerCanMove(bool value)
    {
        SetPlayerCanMove.Invoke(value);
    }
}
