using UnityEngine;
using UnityEngine.UI;

public class AccessibilityToggleHandler : MonoBehaviour
{
    [SerializeField] private Toggle arrowGuidanceToggle;
    [SerializeField] private Toggle assistedObjectMovementToggle;

    
    
    public void SetArrowGuidanceToggle(bool value)
    {
        arrowGuidanceToggle.isOn = value;
    }

    public void SetAssistedObjectMovementToggle(bool value)
    {
        assistedObjectMovementToggle.isOn = value;
    }

    public void ToggleArrowGuidance()
    {
        //arrowGuidanceToggle.isOn = !arrowGuidanceToggle.isOn;
        GlobalOptions.Instance.SetGlobalArrowGuidance(arrowGuidanceToggle.isOn);
        //UIEvents.SetArrowGuidance.Invoke(arrowGuidanceToggle.isOn);
    }

    public void ToggleAssistedObjectMovement()
    {
        //assistedObjectMovementToggle.isOn = !assistedObjectMovementToggle.isOn;
        GlobalOptions.Instance.SetGlobalAssistedObjectMovement(assistedObjectMovementToggle.isOn);
        //UIEvents.SetObjectMovementAssist.Invoke(assistedObjectMovementToggle.isOn);
    }
}
