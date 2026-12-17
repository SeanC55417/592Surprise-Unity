using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum HandPreference 
{
    None,
    LeftHand,
    RightHand
}

public class VrObjectActive : MonoBehaviour
{
    bool isActive = false;
    public bool rightHand = true;

    public bool IsActive {
        get { 
            Debug.Log(isActive);
            return isActive; 
        }
        set {     
            isActive = value; 
            Debug.Log(isActive);
        }
    }

    public void HandOrientation (HandPreference hand)
    {
        switch (hand)
        {
            case HandPreference.None:
            break;
            case HandPreference.LeftHand:
            break;
            case HandPreference.RightHand:
            break;
        }
    }

}
