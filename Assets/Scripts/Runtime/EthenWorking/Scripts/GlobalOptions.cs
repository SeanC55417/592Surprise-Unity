using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public class GlobalOptions : MonoBehaviour
{
    public static GlobalOptions Instance;
    
    // Audio
    public AudioMixerGroup SFXMixerGroup;
    public AudioMixerGroup BGMMixerGroup;
    public AudioMixerGroup UIMixerGroup;
    
    // UI
    public UITypeOptions UIType = UITypeOptions.ScrollingHerbal;
    
    // Guidance
    public bool RestrictiveGrabbing;
    public bool AssistedObjectMovement;
    public bool ArrowGuidance = false;
    public bool ShowNamesOnHover;


    [SerializeField] private List<GrabbableObject> AlwaysGrabbables;

    private void Start()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Debug.LogError($"[GameManager/Global Options] Two instances of singleton GlobalOptions.cs! Second on: {gameObject.name}");
        }

        if (RestrictiveGrabbing)
        {
            ToggleAllGrabbables(false);
        }
        else
        {
            ToggleAllGrabbables(true);
        }

        if (AlwaysGrabbables != null)
        {
            foreach (var obj in AlwaysGrabbables)
            {
                // obj.canGrab = true;
                // obj.canEquip = true;
                obj.EnableGrab(true);
                obj.EnableEquip(true);
            }
        }
    }

    public enum UITypeOptions
    {
        StaticBlack,
        ScrollingHerbal
    }

    public void SetGlobalAssistedObjectMovement(bool value)
    {
        Debug.Log($"[GameManager/Global Options] Toggling Global Assisted Object Movement: {value}");
        AssistedObjectMovement = value;
        UIEvents.SetObjectMovementAssist.Invoke(value);
        
    }

    public void SetGlobalArrowGuidance(bool value)
    {
        Debug.Log($"[GameManager/Global Options] Toggling Global Arrow Guidance: {value}");
        ArrowGuidance = value;
        UIEvents.SetArrowGuidance.Invoke(value);
    }
    

    private void ToggleAllGrabbables(bool value)
    {
        Debug.Log($"[GameManager/Global Options] Toggled all objects canGrab/canEquip to {value} -- Restrictive Grab Setting: {RestrictiveGrabbing}");
        GrabbableObject[] allGrabbables =
            GameObject.FindObjectsByType<GrabbableObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (var obj in allGrabbables)
        {
            // obj.canGrab = value;
            // obj.canEquip = value;

            // Eric - changed to use methods to update grab/equip state with correspoding settings

            Debug.Log($"[GameManager/Global Options] Setting Grabbable Object: {obj.name} canGrab/canEquip to {value}");
            obj.EnableGrab(value);
            obj.EnableEquip(value);
        }
    }
}


