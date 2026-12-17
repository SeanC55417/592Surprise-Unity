using UnityEngine;
using System.Collections.Generic;
using Unity.Mathematics;

public class PickupObject : MonoBehaviour
{
    [Header("General")]
    public Transform playerCamera;
    [SerializeField] private float objectInteractionRange = 5f;
    [SerializeField] private GameObject pickupShadowDecalObject;
    
    [Header("Grabbing")]
    [SerializeField] private float grabForce = 50f;
    [SerializeField] private float rotationForce = 5f;
    [SerializeField] private float damping = 5f;
    [SerializeField] private float scrollStrength = 20f;
    [SerializeField] private float minGrabDistance = 1f;
    [SerializeField] private bool useWorldRotation = false;
    [HideInInspector] public GameObject grabbedObject;
    private GameObject tempGrabbedFrom;
    private Rigidbody grabbedObjectRb;
    private float grabbedDistance;
    private GrabbableObject grabbedObjectScript;

    //  This allows for tutorial/sequence steps to identify when objects are grabbed without hard refs
    

    [Header("Equipping")]
    public Transform handPosition;
    [HideInInspector] public GameObject equippedObject;
    private Rigidbody equippedObjectRb;
    private SnapObject equippedSnapObject;
    private readonly List<Collider> objectColliders = new();
    private int originalLayer = 0;  // Default
    SnapZone closestSnapZone = null;
    private Vector3 defaultHandPosition;
    private quaternion defaultHandRotation;

    private PlayerControls controls;

    private void Awake()
    {
        controls = new PlayerControls();
        handPosition.transform.GetLocalPositionAndRotation(out Vector3 pos, out Quaternion rot);
        defaultHandPosition = pos;
        defaultHandRotation = rot;
    }

    private void OnEnable()
    {
        controls.Player.Enable();
        
        controls.Player.Click.performed += ctx => UIClick();
        controls.Player.RightClick.performed += ctx => EquippedAction();
        // controls.Player.RightClick.performed += ctx => UseAction();
        controls.Player.Click.started += ctx => AttemptGrab();
        controls.Player.Click.canceled += ctx => Drop();
        controls.Player.SpaceBar.started += ctx => ToggleRotationTarget();
        controls.Player.ObjectDistance.performed += ctx => AdjustGrabDistance(ctx.ReadValue<Vector2>().y);
        controls.Player.Equip.performed += ctx => ToggleEquip();
    }

    private void OnDisable()
    {
        controls.Player.Disable();
    }


    private GameObject tempVisualClone; // Will remove later
    private void LateUpdate()
    {
        if (grabbedObject != null)
        {
            HandleGrabForce();
            HandleGrabShadow();

            // [Temp]
            // Object be moving so going to create a clone and parent it like the equip object that does work to maintain sanity
            if (tempVisualClone == null)
            {
                tempVisualClone = Instantiate(grabbedObject, handPosition);
                tempVisualClone.transform.SetLocalPositionAndRotation(Vector3.zero, quaternion.identity);
                tempVisualClone.SetActive(false);
            }
            CheckIfShowAvailableZones(tempVisualClone);
        }
            
        if (equippedSnapObject != null)
        {
            DetectSnapZone();
            CheckIfShowAvailableZones(equippedObject);
        }
            
    }
    private void CheckIfShowAvailableZones(GameObject go)
    {
        if(!go.TryGetComponent(out SnapObject snapObject)) return;

        if (snapObject.showAllAvailableSnaps)
        {
            foreach (SnapZone zone in snapObject.snapZones)
            {
                if (zone.snapZoneActive)
                {
                    zone.ShowSnapVisual(go);
                }
            }
        }
    }

    #region Grabbing
    private void HandleGrabForce()
    {
        if (grabbedObjectRb == null) return;

        // Compute target position based on grab distance
        Vector3 targetPosition = playerCamera.position + playerCamera.forward * grabbedDistance;
        Vector3 toTarget = targetPosition - grabbedObject.transform.position;
        Vector3 velocityCorrection = toTarget * grabForce - grabbedObjectRb.linearVelocity * damping;
        
        grabbedObjectRb.AddForce(velocityCorrection * Time.deltaTime, ForceMode.Acceleration);

        // Rotation relative to player camera or world
        Quaternion targetRotation = useWorldRotation ? Quaternion.identity : playerCamera.rotation;

        // Smooth rotation alignment
        Quaternion rotationDifference = targetRotation * Quaternion.Inverse(grabbedObject.transform.rotation);
        rotationDifference.ToAngleAxis(out float rotationAngle, out Vector3 rotationAxis);
        
        if (rotationAngle > 180) rotationAngle -= 360;

        if (Mathf.Abs(rotationAngle) > 1f) // Prevent micro-adjustments
        {
            Vector3 torque = rotationAxis * (rotationAngle * rotationForce);
            grabbedObjectRb.AddTorque(torque, ForceMode.Acceleration);
        }

        // Check SnapZones
        if (grabbedObject.TryGetComponent(out SnapObject snapObject))
        {
            snapObject.CheckAndRenderIfInSnapZone();
        }

    }

    private void AttemptGrab()
    {
        if (grabbedObject != null) return;

        if (RaycastCheck(out RaycastHit hit, objectInteractionRange, LayerMask.GetMask("Default")))
        {
            Grab(hit.transform.gameObject, hit.distance);
        }
    }

    private void Grab(GameObject grabTarget, float distanceGrabbed)
    {
        if (!grabTarget.TryGetComponent(out Rigidbody objectRb)) return;
        if (!grabTarget.TryGetComponent(out GrabbableObject grabScrip)) return;
        if (grabScrip.broken) return;
        if (!grabScrip.canGrab) return;

        grabbedObjectScript = grabScrip;
        grabbedObject = grabTarget;
        grabbedObjectRb = objectRb;
        grabbedDistance = Mathf.Clamp(distanceGrabbed, 0.5f, objectInteractionRange);

        grabbedObjectRb.useGravity = false;
        grabbedObjectRb.linearDamping = 5f;
        grabbedObjectRb.angularDamping = 5f;

        // Snap zone
        if (grabbedObject.TryGetComponent(out SnapObject snapObject))
        {
            // Check if removing from existing snap zone and unlink
            if (snapObject.snapZoneLinked != null){
                snapObject.snapZoneLinked.objectSetInSnapZone = null;
                snapObject.snapZoneLinked = null;
            }
        }

        originalLayer = grabbedObject.layer == LayerMask.NameToLayer("UI") ? originalLayer : grabbedObject.layer;
        SetLayerRecursively(grabbedObject, LayerMask.NameToLayer("UI"));
        
        PlayerEvents.PlayerGrabbedObject.Invoke(grabbedObject);
        pickupShadowDecalObject.SetActive(true);
        grabbedObjectScript.OnGrab();
    }

    public void Drop()
    {
        if (grabbedObject == null || grabbedObjectRb == null) return;

        grabbedObjectRb.useGravity = true;
        grabbedObjectRb.linearDamping = 0f;
        grabbedObjectRb.angularDamping = 0.05f;

        // Snap
        if (grabbedObject.TryGetComponent(out SnapObject snapObject))
        {
            SnapZone closestSnapZone = snapObject.GetClosestAvailableSnapZone();
            if (closestSnapZone != null)
            {
                grabbedObjectRb.linearVelocity = Vector3.zero;
                grabbedObjectRb.angularVelocity = Vector3.zero;
                snapObject.TrySnap(closestSnapZone);
            }
        }

        SetLayerRecursively(grabbedObject, originalLayer);

        PlayerEvents.PlayerDroppedObject.Invoke(grabbedObject);
        grabbedObjectScript.OnDrop();
        pickupShadowDecalObject.SetActive(false);
        grabbedObject = null;
        grabbedObjectRb = null;
        grabbedObjectScript = null;

        tempVisualClone = null;
    }

    private void ToggleRotationTarget()
    {
        if (grabbedObject == null || grabbedObjectRb == null) return;
        useWorldRotation = !useWorldRotation;
    }

    private void AdjustGrabDistance(float scrollInput)
    {
        if (grabbedObject == null || scrollInput == 0f) return;

        grabbedDistance = Mathf.Clamp(grabbedDistance + (scrollInput * scrollStrength * Time.deltaTime * 10f), minGrabDistance, objectInteractionRange);
    }

    public bool Take()
    {
        if (grabbedObject == null) return false;
        Drop();
        return true;
    }

    private void HandleGrabShadow()
    {
        pickupShadowDecalObject.transform.position = grabbedObjectRb.transform.position;
    }

#endregion
#region UI Clicks
    private void UIClick()
    {
        int layerMask = LayerMask.GetMask("Default", "UI", "Menu");
        if (!RaycastCheck(out RaycastHit hit, Mathf.Infinity, layerMask)) return;

        GameObject hitObject = hit.collider.gameObject;

        if (hitObject.TryGetComponent(out UnityEngine.UI.Button button))
        {
            button.onClick.Invoke();
        }
        if (hitObject.TryGetComponent(out UnityEngine.UI.Toggle toggle))
        {
            toggle.isOn = !toggle.isOn;
        }
    }
#endregion
#region Equipped Action Click
    private void EquippedAction()
    {
        Debug.Log("Action");
        if (equippedObject == null) return;
        if (!equippedObject.TryGetComponent(out EquipAction equipAction)) return;


        if (!equipAction.interactableHitBased)
        {
            equipAction.ActionWithNudge();
            Debug.Log("Action With Nudge ()");
            return;
        }

        int layerMask = LayerMask.GetMask("Default", "UI", "Menu");
        if (!RaycastCheck(out RaycastHit hit, Mathf.Infinity, layerMask)) return;

        GameObject hitObject = hit.collider.gameObject;
        Debug.Log($"Action Cast: hit {hitObject.name}");
        if (equipAction.IsInInteractionListAndActive(hitObject))
        {
            equipAction.ActionWithNudge();
        }
    }
#endregion
// #region Use Action Click 
//     private void UseAction()
//     {
//         Debug.Log("Use Action");
//         if (equippedObject != null) return;
//         if (equippedObject.TryGetComponent(out Usable usable)) return;

//         int layerMask = LayerMask.GetMask("Default", "UI", "Menu");
//         if (!RaycastCheck(out RaycastHit hit, Mathf.Infinity, layerMask)) return;

//         GameObject hitObject = hit.collider.gameObject;
//         Debug.Log($"Use Cast: hit {hitObject.name}");

//         usable.Use(hitObject);
//     }

// #endregion
#region Equipping
    private void ToggleEquip()
    {
        if (equippedObject != null)
        {
            UnEquip();
            return;
        }

        if (RaycastCheck(out RaycastHit hit, objectInteractionRange, LayerMask.GetMask("Default")))
        {
            Equip(hit.transform.gameObject);
        }
    }
    private void Equip(GameObject equipTarget)
    {
        if (!equipTarget.TryGetComponent(out Rigidbody equipTargetRb)) return;
        if (!equipTarget.TryGetComponent(out GrabbableObject grabScrip)) return;
        if (grabScrip.broken) return;
        if (!grabScrip.canEquip) return;
        
        equippedObjectRb = equipTargetRb;
        equippedObjectRb.linearVelocity = Vector3.zero;
        equippedObjectRb.angularVelocity = Vector3.zero;
        equippedObjectRb.useGravity = false;

        if (equipTarget.TryGetComponent(out SnapObject equipTargetSnapObject))
        {
            // Check if unlinking snap zone
            if (equipTargetSnapObject.snapZoneLinked != null)
            {
                equipTargetSnapObject.snapZoneLinked.objectSetInSnapZone = null;
                equipTargetSnapObject.snapZoneLinked = null;
            }
            equippedSnapObject = equipTargetSnapObject;
        }
        if (grabbedObject != null)
            Drop();

        equippedObject = equipTarget;

        Vector3 holdPosition;
        Quaternion holdRotation;

        if (equipTarget.TryGetComponent(out PickableObjectProperties properties))
        {
            holdPosition = properties.preferredHeldPosition;
            holdRotation = properties.preferredHeldRotation;
            handPosition.transform.SetLocalPositionAndRotation(holdPosition, holdRotation);
        }
        else
        {
            handPosition.transform.SetLocalPositionAndRotation(defaultHandPosition, defaultHandRotation);
        }

        equipTarget.transform.parent = handPosition;
        equipTarget.transform.SetLocalPositionAndRotation(Vector3.zero, quaternion.identity);

        objectColliders.Clear();
        objectColliders.AddRange(equipTarget.GetComponentsInChildren<Collider>());
        foreach (Collider col in objectColliders)
            col.enabled = false;
        
        originalLayer = equipTarget.layer == LayerMask.NameToLayer("UI") ? originalLayer : equipTarget.layer;
        SetLayerRecursively(equipTarget, LayerMask.NameToLayer("UI"));

        PlayerEvents.PlayerEquippedObject.Invoke(equippedObject);
    }

    public void UnEquip()
    {
        if (equippedObject == null) return;

        if (!equippedObject.GetComponent<TextPanel>())
            equippedObjectRb.useGravity = true;

        foreach (Collider col in objectColliders)
            col.enabled = true;

        SetLayerRecursively(equippedObject, originalLayer);

        equippedObject.transform.SetParent(null);
        
        if(closestSnapZone != null && equippedObject.TryGetComponent(out SnapObject snapObject) && closestSnapZone.snapZoneActive)
        {
            snapObject.TrySnap(closestSnapZone);
        }
        else
        {
            Vector3 dropPosition = RaycastCheck(out RaycastHit hit, objectInteractionRange, LayerMask.GetMask("Default")) 
                ? hit.point + Vector3.up * 0.1f 
                : playerCamera.position + playerCamera.forward * objectInteractionRange;

            equippedObjectRb.transform.SetPositionAndRotation(dropPosition, Quaternion.identity);
        }
        
        PlayerEvents.PlayerUnquippedObject.Invoke(equippedObject);
        equippedSnapObject = null;
        equippedObject = null;
        equippedObjectRb = null;
        objectColliders.Clear();
    }


    private void SetLayerRecursively(GameObject obj, int newLayer)
    {
        if (obj == null) return;
        obj.layer = newLayer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, newLayer);
        }
    }

    private void DetectSnapZone()
    {
        RaycastHit[] hits = RaycastCheckAll(objectInteractionRange);

        SnapZone[] availableSnapZones = equippedSnapObject.snapZones;
        HashSet<SnapZone> hitSnapZones = new();

        // Find the closest SnapZone in the hit results
        float closestDistance = Mathf.Infinity;
        closestSnapZone = null;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.TryGetComponent(out SnapZone snapZone))
            {
                if (snapZone.objectSetInSnapZone != null || snapZone.snapZoneActive == false) continue;

                hitSnapZones.Add(snapZone); // Store hit snap zones

                float distance = Vector3.Distance(playerCamera.position, hit.point);

                // Keep track of the closest SnapZone
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closestSnapZone = snapZone;
                }
            }
        }

        // Disable renderers of SnapZones that were NOT hit
        foreach (SnapZone snapZone in availableSnapZones)
        {
            bool wasHit = hitSnapZones.Contains(snapZone);
            if (wasHit)
            {
                snapZone.ShowSnapVisual(equippedObject);
            }
            else
            {
                if (equippedSnapObject.showAllAvailableSnaps)
                    continue;
                
                snapZone.RemoveCloneRender();
            }
        }
    }


    public GameObject GetEquippedObject() => equippedObject;
#endregion
    private bool RaycastCheck(out RaycastHit hit, float range, int layerMask)
    {
        return Physics.Raycast(playerCamera.position, playerCamera.forward, out hit, range, layerMask, QueryTriggerInteraction.Ignore);
    }

    private RaycastHit[] RaycastCheckAll(float range)
    {
        return Physics.RaycastAll(
            playerCamera.position, 
            playerCamera.forward, 
            range, 
            Physics.DefaultRaycastLayers, // No LayerMask required
            QueryTriggerInteraction.Collide // Detect trigger colliders (SnapZones)
        );
    }

}
