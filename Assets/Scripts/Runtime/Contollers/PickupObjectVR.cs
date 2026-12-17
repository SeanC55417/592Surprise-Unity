using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.InputSystem;

public class PickupObjectVR : MonoBehaviour
{
    [Header("General")]
    public Transform playerCamera;
    [SerializeField] private GameObject pickupShadowDecalObject;

    [Header("Interactors")]
    public NearFarInteractor rightHandInteractor;
    public NearFarInteractor leftHandInteractor;

    [Header("Input Actions")]
    public InputActionReference leftActivate;  // Trigger (left hand)
    public InputActionReference rightActivate; // Trigger (right hand)

    [HideInInspector] public GameObject grabbedObjectLeft;
    [HideInInspector] public GameObject grabbedObjectRight;
    [HideInInspector] public GameObject leftHoveredObject;
    [HideInInspector] public GameObject rightHoveredObject;

    private Rigidbody grabbedObjectRbLeft;
    private Rigidbody grabbedObjectRbRight;
    private GrabbableObject grabbedObjectScriptLeft;
    private GrabbableObject grabbedObjectScriptRight;

    private void OnEnable()
    {
        if (rightHandInteractor != null)
        {
            rightHandInteractor.selectEntered.AddListener(OnSelectEnteredRight);
            rightHandInteractor.selectExited.AddListener(OnSelectExitedRight);
            // NEW: add hover listeners
            rightHandInteractor.hoverEntered.AddListener(OnHoverEnteredRight);
            rightHandInteractor.hoverExited.AddListener(OnHoverExitedRight);
        }

        if (leftHandInteractor != null)
        {
            leftHandInteractor.selectEntered.AddListener(OnSelectEnteredLeft);
            leftHandInteractor.selectExited.AddListener(OnSelectExitedLeft);
            // NEW: add hover listeners
            leftHandInteractor.hoverEntered.AddListener(OnHoverEnteredLeft);
            leftHandInteractor.hoverExited.AddListener(OnHoverExitedLeft);
        }

        if (leftActivate != null)
            leftActivate.action.performed += OnLeftTriggerPressed;

        if (rightActivate != null)
            rightActivate.action.performed += OnRightTriggerPressed;
    }

    private void OnDisable()
    {
        if (rightHandInteractor != null)
        {
            rightHandInteractor.selectEntered.RemoveListener(OnSelectEnteredRight);
            rightHandInteractor.selectExited.RemoveListener(OnSelectExitedRight);
            // NEW: remove hover listeners
            rightHandInteractor.hoverEntered.RemoveListener(OnHoverEnteredRight);
            rightHandInteractor.hoverExited.RemoveListener(OnHoverExitedRight);
        }

        if (leftHandInteractor != null)
        {
            leftHandInteractor.selectEntered.RemoveListener(OnSelectEnteredLeft);
            leftHandInteractor.selectExited.RemoveListener(OnSelectExitedLeft);
            // NEW: remove hover listeners
            leftHandInteractor.hoverEntered.RemoveListener(OnHoverEnteredLeft);
            leftHandInteractor.hoverExited.RemoveListener(OnHoverExitedLeft);
        }

        if (leftActivate != null)
            leftActivate.action.performed -= OnLeftTriggerPressed;

        if (rightActivate != null)
            rightActivate.action.performed -= OnRightTriggerPressed;
    }

    private void OnRightTriggerPressed(InputAction.CallbackContext context)
    {
        TryTriggerUIButton(true);
    }

    private void OnLeftTriggerPressed(InputAction.CallbackContext context)
    {
        TryTriggerUIButton(false);
    }

    private void TryTriggerUIButton(bool isRightHand)
    {
        GameObject hovered = isRightHand ? rightHoveredObject : leftHoveredObject;

        if (hovered == null)
        {

            Debug.Log($"{"[" + GetType().Name +"]"} Hovered == null");
            return;
        }
        
        Debug.Log($"{"[" + GetType().Name + "]"} Trigger pressed: {(isRightHand ? "Right" : "Left")}\nObjectHovered: {hovered.name}");

        var button = hovered.GetComponent<Button>();
        if (button != null && button.interactable)
        {
            Debug.Log($"Trigger clicked on hovered object: {hovered.name} (hand: {(isRightHand ? "Right" : "Left")})");
            button.onClick.Invoke();
        }
        else
        {
            Debug.Log($"{"[" + GetType().Name + "]"} Button null for {hovered.name}");
        }
    }

    private void OnSelectEnteredRight(SelectEnterEventArgs args)
    {
        AttemptGrab(args.interactorObject as XRBaseInteractor, true);
    }

    private void OnSelectEnteredLeft(SelectEnterEventArgs args)
    {
        AttemptGrab(args.interactorObject as XRBaseInteractor, false);
    }

    private void OnSelectExitedRight(SelectExitEventArgs args)
    {
        if (grabbedObjectRight == args.interactableObject.transform.gameObject)
        {
            grabbedObjectRight.gameObject.layer = LayerMask.NameToLayer("Default");
            grabbedObjectRbRight = null;
            Drop(true); // Pass true for right hand
        }
    }

    private void OnSelectExitedLeft(SelectExitEventArgs args)
    {
        if (grabbedObjectLeft == args.interactableObject.transform.gameObject)
        {
            grabbedObjectLeft.gameObject.layer = LayerMask.NameToLayer("Default");
            grabbedObjectRbLeft = null;
            Drop(false); // Pass false for left hand
        }
    }

    private void AttemptGrab(XRBaseInteractor interactor, bool isRightHand)
    {
        GameObject grabbedObject = isRightHand ? grabbedObjectRight : grabbedObjectLeft;
        if (grabbedObject != null)
            return;

        var selected = interactor.interactablesSelected.Count > 0
            ? interactor.interactablesSelected[0] as UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable
            : null;

        if (selected != null && selected.transform != null)
            Grab(selected.transform.gameObject, isRightHand);
    }

    private void Grab(GameObject grabTarget, bool isRightHand)
    {
        if (!grabTarget.TryGetComponent(out Rigidbody objectRb)) return;
        if (!grabTarget.TryGetComponent(out GrabbableObject grabScript)) return;
        if (grabScript.broken || !grabScript.canGrab) return;

        grabScript.inSnapPosition = false;
        grabScript.canSnap = false;

        // Check if the object is already grabbed by the other hand
        if (grabTarget == grabbedObjectLeft || grabTarget == grabbedObjectRight)
        {
            if (isRightHand)
            {
                grabbedObjectRight = grabbedObjectLeft;
                grabbedObjectRbRight = grabbedObjectRbLeft;
                grabbedObjectScriptRight = grabbedObjectScriptLeft;
            }
            else
            {
                grabbedObjectLeft = grabbedObjectRight;
                grabbedObjectRbLeft = grabbedObjectRbRight;
                grabbedObjectScriptLeft = grabbedObjectScriptRight;
            }
            return;
        }

        // Assign the grabbed object to the appropriate hand
        if (isRightHand)
        {
            grabbedObjectRight = grabTarget;
            grabbedObjectRbRight = objectRb;
            grabbedObjectScriptRight = grabScript;
        }
        else
        {
            grabbedObjectLeft = grabTarget;
            grabbedObjectRbLeft = objectRb;
            grabbedObjectScriptLeft = grabScript;
        }

        if (grabTarget.TryGetComponent(out SnapObject snap) && snap.snapZoneLinked != null)
        {
            snap.snapZoneLinked.objectSetInSnapZone = null;
            snap.snapZoneLinked = null;
        }

        SetLayerRecursively(grabTarget, LayerMask.NameToLayer("UI"));

        pickupShadowDecalObject?.SetActive(true);
        grabScript.OnGrab();
        PlayerEvents.PlayerGrabbedObject.Invoke(grabTarget);
    }

    private void SetLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, layer);
        }
    }

    public void Drop(bool isRightHand)
    {
        GameObject grabbedObject = isRightHand ? grabbedObjectRight : grabbedObjectLeft;
        Rigidbody grabbedObjectRb = isRightHand ? grabbedObjectRbRight : grabbedObjectRbLeft;
        GrabbableObject grabbedObjectScript = isRightHand ? grabbedObjectScriptRight : grabbedObjectScriptLeft;

        if (grabbedObjectScript != null)
        {
            grabbedObjectScript.OnDrop();
            grabbedObjectScript.canSnap = true;
        }
        else
        {
            Debug.LogWarning($"Grabbed object script is null for {grabbedObject.name}");
        }

        // Reset the layer of the object and its children to the default layer
        SetLayerRecursively(grabbedObject, LayerMask.NameToLayer("Default"));

        PlayerEvents.PlayerDroppedObject?.Invoke(grabbedObject);
        pickupShadowDecalObject?.SetActive(false);

        if (isRightHand)
        {
            grabbedObjectRight = null;
            grabbedObjectRbRight = null;
            grabbedObjectScriptRight = null;
        }
        else
        {
            grabbedObjectLeft = null;
            grabbedObjectRbLeft = null;
            grabbedObjectScriptLeft = null;
        }
    }

    // NEW: Hover tracking methods
    private void OnHoverEnteredRight(HoverEnterEventArgs args)
    {
        rightHoveredObject = args.interactableObject.transform.gameObject;
        Debug.Log($"[PickupObjectVR] Right hand hovering: {rightHoveredObject.name}");
    }

    private void OnHoverExitedRight(HoverExitEventArgs args)
    {
        rightHoveredObject = null;
        Debug.Log("[PickupObjectVR] Right hand hover exited");
    }

    private void OnHoverEnteredLeft(HoverEnterEventArgs args)
    {
        leftHoveredObject = args.interactableObject.transform.gameObject;
        Debug.Log($"[PickupObjectVR] Left hand hovering: {leftHoveredObject.name}");
    }

    private void OnHoverExitedLeft(HoverExitEventArgs args)
    {
        leftHoveredObject = null;
        Debug.Log("[PickupObjectVR] Left hand hover exited");
    }
}
