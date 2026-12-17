using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

public class PlanarObjectInteractor : MonoBehaviour
{
    [Header("Dependencies")]
    public PlayerInput playerInput;
    public POICam POICam;
    [SerializeField] private GameObject plane;
    [SerializeField] private GameObject back_plane;

    [Header("Settings")]
    public float RotationXSpeed = 100f;
    [SerializeField] private float grabForce = 10f;
    [SerializeField] private UnityEvent OnExit;
    [SerializeField] private bool debugAutoStartPOI;

    public enum RotationMode { XAxis, ZAxis }
    public enum PlaneAxis { XY, ZY }
    public bool InvertRotationKeys = false;
    
    [SerializeField] private RotationMode rotationMode = RotationMode.XAxis;
    [SerializeField] private PlaneAxis planeAxis = PlaneAxis.ZY;
    [SerializeField] private PlanarObject.ManipulateType currentManipulateType;

    [SerializeField] private List<PlanarObject> PlanarObjects;
    [SerializeField] private List<PlanarObject> BackPlanarObjects;

    [Tooltip("Fill colliders to enable for this interactor")] [SerializeField]
    private List<FillCollider> FillColliders;

    [SerializeField] private List<Collider> collidersToDisableOnGrab;

    [Tooltip("Only objects this close to a plane (along the plane's normal) and to this interactor (along the plane) " +
             "take part in a POI session, so objects left at other stations (e.g. the hemocytometer in the microscope) stay put.")]
    [SerializeField] private float poiAreaDepth = 1f;
    [SerializeField] private float poiAreaWidth = 3f;

    
    
    #region Private Fields
    
    private GameObject grabbedObject;
    private Rigidbody grabbedObjectRb;
    private PlanarObject grabbedPO;
    private float planePosZ;
    private Vector3 _cachedObjectPos;
    private float _rotateInput = 0f;
    private float _currentXRotation = 0f;
    private RigidbodyConstraints _originalConstraints;
    private Quaternion grabbedDefaultRotation;
    private bool _isKinematic;
    private GameObject _activePlane;
    // Objects inside the hood when the POI session began; only these are aligned and reset.
    private readonly List<PlanarObject> _sessionObjects = new();
    // A quick click (press and release) picks a part up and keeps it until the next click, so Q/E can turn it
    // without holding the mouse button. Holding and dragging works as before.
    private const float ClickToHoldSeconds = 0.3f;
    private float _grabPressTime;
    private bool _stickyGrab;
    
    #endregion

    #region Input Actions
    private InputAction grab;
    private InputAction drag;
    private InputAction rotateAxisX;
    private InputAction exit;
    private InputAction clickAction;
    private InputAction useAction;
    private InputAction screenMenuAction;
    #endregion
    
    
    
    private void Awake()
    {
        
        grab = playerInput.actions["Grab"];
        drag = playerInput.actions["Drag"];
        rotateAxisX = playerInput.actions["RotateAxisX"];
        exit = playerInput.actions["Exit"];
        clickAction = playerInput.actions["ClickP"];
        useAction = playerInput.actions["Use"];
        screenMenuAction = playerInput.actions.FindAction("ScreenMenu", true);
        Debug.Log($"{clickAction}");
    }

    IEnumerator Start()
    {
        yield return new WaitForSeconds(2.0f);
        if(debugAutoStartPOI) BeginPOI(false);
    }

    private void CacheAlignmentValues()
    {
        foreach (PlanarObject po in _sessionObjects)
        {
            po.SetAlignmentPositionAndRotation();
        }
    }

    private void ResetAlignmentValues()
    {
        foreach (PlanarObject po in _sessionObjects)
        {
            po.ResetAlignmentPositionAndRotation();
        }
    }

    private bool IsInPoiArea(PlanarObject po, GameObject objectPlane)
    {
        if (po.AlignmentObject == null) return false;
        Vector3 offset = po.AlignmentObject.transform.position - objectPlane.transform.position;
        Vector3 fromCenter = po.AlignmentObject.transform.position - transform.position;
        return planeAxis == PlaneAxis.ZY
            ? Mathf.Abs(offset.x) <= poiAreaDepth && Mathf.Abs(fromCenter.z) <= poiAreaWidth
            : Mathf.Abs(offset.z) <= poiAreaDepth && Mathf.Abs(fromCenter.x) <= poiAreaWidth;
    }
    
    public void BeginPOI(bool frontPlane, Transform poiCameraSnapPosition = null)
    {
        playerInput.SwitchCurrentActionMap("Planar Interaction");
        PlayerEvents.SetPlayerCanMove.Invoke(false);
        POICam.gameObject.SetActive(true);
        POICam.SmoothCameraMove(poiCameraSnapPosition);
        HandleCursorLock(false);

        SetActivePlane(frontPlane);
        
        _sessionObjects.Clear();
        foreach (PlanarObject po in PlanarObjects)
        {
            if (!IsInPoiArea(po, plane) || _sessionObjects.Contains(po)) continue;
            _sessionObjects.Add(po);
            var pos = po.AlignmentObject.transform.position;
            switch (planeAxis)
            {
                case(PlaneAxis.XY):
                    pos.z = plane.transform.position.z;
                    po.AlignmentObject.transform.position = pos;
                    break;
                case(PlaneAxis.ZY):
                    pos.x = plane.transform.position.x;
                    po.AlignmentObject.transform.position = pos;
                    break;
            }
        }
        
        foreach (PlanarObject po in BackPlanarObjects)
        {
            if (!IsInPoiArea(po, back_plane) || _sessionObjects.Contains(po)) continue;
            _sessionObjects.Add(po);
            var pos = po.AlignmentObject.transform.position;
            switch (planeAxis)
            {
                case(PlaneAxis.XY):
                    pos.z = back_plane.transform.position.z;
                    po.AlignmentObject.transform.position = pos;
                    break;
                case(PlaneAxis.ZY):
                    pos.x = back_plane.transform.position.x;
                    po.AlignmentObject.transform.position = pos;
                    break;
            }
        }

        foreach (FillCollider fc in FillColliders)
        {
            fc.enabled = true;
        }

        // Unsubscribe first so starting a session twice doesn't double every grab and click.
        grab.performed -= OnGrabPerformed;
        grab.canceled -= OnGrabCanceled;
        rotateAxisX.performed -= OnRotateAxisXPerformed;
        rotateAxisX.canceled -= OnRotateAxisXCanceled;
        clickAction.performed -= Click;
        grab.performed += OnGrabPerformed;
        grab.canceled += OnGrabCanceled;
        PlayerEvents.PlayerSnappedObject.RemoveListener(OnSessionSnap);
        PlayerEvents.PlayerSnappedObject.AddListener(OnSessionSnap);
        _stickyGrab = false;
        rotateAxisX.performed += OnRotateAxisXPerformed;
        rotateAxisX.canceled += OnRotateAxisXCanceled;
        clickAction.performed += Click;
        //useAction = playerC
        
        CacheAlignmentValues();

        grab.Enable();
        drag.Enable();
        rotateAxisX.Enable();
        exit.Enable();
        clickAction.Enable();
        useAction.Enable();

        // Ensure the player can still open the screen menu while in POI mode.
        // The ScreenMenu action is typically on the "Player" map, which is swapped out during POI.
        if (screenMenuAction != null)
            screenMenuAction.Enable();
        
        ResetAlignmentValues();
    }

    public void EndPOI()
    {
        POICam.ReturnCameraToCachedPosition();
        HandleCursorLock(true);

        grab.performed -= OnGrabPerformed;
        grab.canceled -= OnGrabCanceled;
        rotateAxisX.performed -= OnRotateAxisXPerformed;
        rotateAxisX.canceled -= OnRotateAxisXCanceled;
        clickAction.performed -= Click;
        PlayerEvents.PlayerSnappedObject.RemoveListener(OnSessionSnap);
        _stickyGrab = false;
        


        grab.Disable();
        drag.Disable();
        rotateAxisX.Disable();
        exit.Disable();

        // Restore Player last so its Exit and ScreenMenu actions stay enabled.
        playerInput.SwitchCurrentActionMap("Player");
        
        if (grabbedObjectRb != null)
        {
            var held = grabbedObjectRb.GetComponent<GrabbableObject>();
            grabbedObjectRb.constraints = _originalConstraints;
            grabbedObjectRb.linearVelocity = Vector3.zero;
            if (held == null || !held.inSnapPosition)
            {
                // Still in hand when the close-up ends: put it back where it was picked up.
                grabbedObjectRb.isKinematic = _isKinematic;
                grabbedObjectRb.useGravity = true;
                grabbedObjectRb.position = _cachedObjectPos;
                ResetAlignmentValues();
            }
            if (held != null) { held.canSnap = true; held.heldInCloseUp = false; }
        }

        grabbedObject = null;
        grabbedObjectRb = null;
        _currentXRotation = 0f;
        
        foreach (FillCollider fc in FillColliders)
        {
            fc.enabled = false;
        }
        
        ToggleColliders(true);
        
        ResetAlignmentValues();

        OnExit?.Invoke();
    }

    public void SetActivePlane(bool front)
    {
        if (front)
        {
            _activePlane = plane;
        }
        else
        {
            _activePlane = back_plane;
        }
    }
    private void ToggleColliders(bool value)
    {
        foreach (Collider col in collidersToDisableOnGrab)
        {
            col.enabled = value;
        }
    }

    private void OnGrabPerformed(InputAction.CallbackContext ctx)
    {
        if (_stickyGrab && grabbedObject != null)
        {
            // Second click of a click-to-hold: let go here.
            _stickyGrab = false;
            ReleaseGrabbed();
            return;
        }
        _stickyGrab = false;

        Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
        if (Physics.Raycast(ray, out RaycastHit hit, 5f, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
        {
            Debug.Log($"HIT: {hit.collider.gameObject.name}");
                
            var grabbableObject = FindGrabbableObject(hit.collider.gameObject);
            if (grabbableObject == null) { Debug.Log($"[POI] {hit.collider.name} has no GrabbableObject"); return; }
            if (!grabbableObject.canGrab) { Debug.Log($"[POI] {grabbableObject.name} can't be grabbed right now (canGrab false)"); return; }

            grabbedObject = grabbableObject.gameObject;
            grabbedObjectRb = grabbedObject.GetComponent<Rigidbody>();
            grabbedDefaultRotation = grabbableObject.GetInitialRotation();

            if (grabbedObjectRb != null)
            {
                _cachedObjectPos = grabbedObjectRb.position;
                grabbedObjectRb.useGravity = false;
                _isKinematic = grabbedObjectRb.isKinematic;
                grabbedObjectRb.isKinematic = false;
                

                _originalConstraints = grabbedObjectRb.constraints;
                // Only Q/E turn a held part (they set its rotation directly); bumping into things must not tip it.
                grabbedObjectRb.constraints = RigidbodyConstraints.FreezeRotation;

                ToggleColliders(false);

                currentManipulateType = GetManipulationType(grabbedObject);
                grabbedPO = GetGrabbedPlanarObject(grabbedObject);
                if (grabbedPO != null) grabbedObjectRb.rotation = Quaternion.Euler(grabbedPO.defaultRotationEulers);
                _grabPressTime = Time.unscaledTime;
                GrabbableObject grbl = grabbedObjectRb.GetComponent<GrabbableObject>();
                grbl.inSnapPosition = false;
                grbl.canSnap = false;
                grbl.heldInCloseUp = true;
                PlayerEvents.PlayerGrabbedObject.Invoke(grbl.gameObject);
                Debug.Log($"[POI] grabbed {grabbedObject.name}");
            }
            else
            {
                Debug.Log($"[POI] {grabbableObject.name} has no Rigidbody, so it can't be dragged");
                grabbedObject = null;
            }
        }
    }

    public void SetPlanarObjectOverrides(List<PlanarObject> overrideValues)
    {
        foreach (PlanarObject ovrd in overrideValues)
        {
            foreach (PlanarObject po in PlanarObjects)
            {
                if (ovrd.AlignmentObject == po.AlignmentObject)
                {
                    po.defaultRotationEulers = ovrd.defaultRotationEulers;
                    po.AlignmentOffset = ovrd.AlignmentOffset;
                    po.ManipulationType = ovrd.ManipulationType;
                    po.IsKinematic = ovrd.IsKinematic;
                }
            }
        }
    }
    

    private void OnGrabCanceled(InputAction.CallbackContext ctx)
    {
        if (grabbedObject == null || _stickyGrab) return;
        if (Time.unscaledTime - _grabPressTime < ClickToHoldSeconds)
        {
            // A click rather than a drag: keep holding the part until the next click.
            _stickyGrab = true;
            Debug.Log($"[POI] picked up {grabbedObject.name} with a click; the next click lets go");
            return;
        }
        ReleaseGrabbed();
    }

    private void ReleaseGrabbed()
    {
        if (grabbedObjectRb != null)
        {
            grabbedObjectRb.useGravity = true;
            grabbedObjectRb.constraints = _originalConstraints;
            grabbedObjectRb.linearVelocity = Vector3.zero;
            GrabbableObject grbbed = grabbedObjectRb.gameObject.GetComponent<GrabbableObject>();
            grbbed.canSnap = true;
            grbbed.heldInCloseUp = false;
            PlanarObject tmpPo = GetGrabbedPlanarObject(grabbedObject);
            StartCoroutine(TryToSnapBeforeResetAlignment(grbbed, true, tmpPo));
            
            /*
            if (AlignmentObjects.Contains(grabbedObject))
            {
                Debug.Log("Canceled grab on alignment object");
                grabbedObjectRb.linearVelocity = Vector3.zero;
                
                ResetAlignmentValues();
                /*
                for (int i = 0; i < AlignmentObjects.Count; i++)
                {
                    if (AlignmentObjects[i] == grabbedObject)
                    {
                        grabbedObjectRb.position = AlignmentPositions[i];
                        grabbedObjectRb.rotation = Quaternion.Euler(AlignmentRotations[i]);
                        Debug.Log("Reset Alignment Object");
                    }
                }
                
            }
        
            else
            {
                grabbedObjectRb.position = _cachedObjectPos;
            }
            */
            
            
            ToggleColliders(false);
            
            
        }

        if (grabbedObject != null) Debug.Log($"[POI] let go of {grabbedObject.name}");
        PlayerEvents.PlayerDroppedObject.Invoke(grabbedObject);
        grabbedObject = null;
        grabbedObjectRb = null;
        _currentXRotation = 0f;
    }

    IEnumerator TryToSnapBeforeResetAlignment(GrabbableObject obj, bool setSnapAsAlignment, PlanarObject planarObject)
    {
        yield return new WaitForSeconds(0.15f);
        if (obj == null || obj.gameObject == grabbedObject) yield break; // picked up again meanwhile: leave it in hand
        if (!obj.inSnapPosition)
        {
            // Only the dropped part goes back; resetting every part would yank one the player is holding.
            if (planarObject != null) planarObject.ResetAlignmentPositionAndRotation();
            else ResetAlignmentValues();
        }
        else
        {
            if (setSnapAsAlignment && planarObject != null)
            {
                planarObject.SetAlignmentPositionAndRotation();
            }
        }
        
    }

    /// <summary>
    /// A part snapped during the close-up: its snapped pose becomes the pose the close-up keeps when it ends, and if it
    /// was still in hand it is let go there, so ending the close-up can't move it back to where it was picked up.
    /// </summary>
    private void OnSessionSnap(GameObject snapped, SnapZoneNew zone)
    {
        if (snapped == null) return;
        foreach (PlanarObject po in _sessionObjects)
            if (po.AlignmentObject == snapped) po.SetAlignmentPositionAndRotation();

        if (snapped != grabbedObject) return;
        var snappedGrab = snapped.GetComponent<GrabbableObject>();
        if (snappedGrab != null) snappedGrab.heldInCloseUp = false;
        if (grabbedObjectRb != null)
        {
            grabbedObjectRb.constraints = _originalConstraints;
            if (!grabbedObjectRb.isKinematic) grabbedObjectRb.linearVelocity = Vector3.zero;
        }
        _stickyGrab = false;
        PlayerEvents.PlayerDroppedObject.Invoke(grabbedObject);
        grabbedObject = null;
        grabbedObjectRb = null;
        _currentXRotation = 0f;
    }

    private void OnRotateAxisXPerformed(InputAction.CallbackContext ctx)
    {
        _rotateInput = ctx.ReadValue<float>();
    }

    private void OnRotateAxisXCanceled(InputAction.CallbackContext ctx)
    {
        _rotateInput = 0f;
    }

    private void Update()
    {
        HandleClick();
        HandleUse();
        HandleObjectManipulation();
    }
    private void FixedUpdate()
    {
        if (grabbedObjectRb != null && !grabbedObjectRb.isKinematic)
            HandleGrabPhysics(_activePlane);
    }

    private void HandleObjectManipulation()
    {
        switch (currentManipulateType)
        {
            case(PlanarObject.ManipulateType.ManualRotation):
                RotateGrabbed();
                break;
            case(PlanarObject.ManipulateType.AutoRotate):
                AutoRotateGrabbed();
                break;
                
        }
    }

    private void RotateGrabbed()
    {
        if (grabbedObjectRb == null || Mathf.Abs(_rotateInput) < 0.0001f) return;
        float input = InvertRotationKeys ? -_rotateInput : _rotateInput;
        Vector3 axis = rotationMode == RotationMode.XAxis ? Vector3.right : Vector3.forward;
        grabbedObjectRb.rotation = Quaternion.AngleAxis(input * RotationXSpeed * Time.deltaTime, axis) * grabbedObjectRb.rotation;
    }

    private void AutoRotateGrabbed()
    {
        if(grabbedObjectRb != null && grabbedPO != null)
            grabbedObjectRb.transform.rotation = Quaternion.Euler(grabbedPO.defaultRotationEulers);
    }

    private PlanarObject.ManipulateType GetManipulationType(GameObject obj)
    {
        foreach (PlanarObject po in PlanarObjects)
        {
            if (po.AlignmentObject == obj)
            {
                return po.ManipulationType;
            }
        }
        
        foreach (PlanarObject po in BackPlanarObjects)
        {
            if (po.AlignmentObject == obj)
            {
                return po.ManipulationType;
            }
        } 
        
        return PlanarObject.ManipulateType.ManualRotation;
    }

    private PlanarObject GetGrabbedPlanarObject(GameObject obj)
    {
        foreach (PlanarObject po in PlanarObjects)
        {
            if (po.AlignmentObject == obj)
            {
                return po;
            }
        }
        
        foreach (PlanarObject po in BackPlanarObjects)
        {
            if (po.AlignmentObject == obj)
            {
                return po;
            }
        }
        
        Debug.LogWarning("Warning, failed to identify the correct Planar Object on grab");
        return null;
    }
    
    private void HandleGrabPhysics(GameObject plane)
    {
        Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
        Vector3 normal = planeAxis == PlaneAxis.ZY ? Vector3.right : Vector3.forward;
        var surface = new Plane(normal, plane.transform.position);
        if (!surface.Raycast(ray, out float distance)) return;

        Vector3 offset = ray.GetPoint(distance) - grabbedObjectRb.position;
        grabbedObjectRb.angularVelocity = Vector3.zero;
        grabbedObjectRb.linearVelocity = Vector3.ClampMagnitude(offset * grabForce, 10f);
    }

    private void HandleCursorLock(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
    
    private void HandleUse()
    {
        if (useAction.WasPressedThisFrame() && grabbedObject != null)
        {
            PlayerEvents.PlayerUsedObject.Invoke(grabbedObject.gameObject);
        }

        if (useAction.WasReleasedThisFrame() && grabbedObject != null)
        {
            PlayerEvents.PlayerStoppedUsingObject.Invoke(grabbedObject.gameObject);
        }
    }

    private GrabbableObject FindGrabbableObject(GameObject obj)
    {
        // Explicit Unity null checks: `??` skips Unity's overloaded null, so a missing component could stop the search.
        var found = obj.GetComponent<GrabbableObject>();
        if (found == null) found = obj.GetComponentInParent<GrabbableObject>();
        if (found == null) found = obj.GetComponentInChildren<GrabbableObject>();
        return found;
    }

    private void HandleClick()
    {
        if (clickAction.WasPressedThisFrame())
        {
            //Debug.Log("Handle Click--Click pressed");
            //Click();
        }
    }
    
    private void Click(InputAction.CallbackContext ctx)
    {
        Debug.Log("Planar Click");
        int layerMask = LayerMask.GetMask("Default", "UI", "Menu");
        if (!RaycastCheck(out RaycastHit hit, Mathf.Infinity, layerMask)) return;
        hit = PlayerController.ClickThroughShell(_lastClickRay, hit, layerMask);

        GameObject hitObject = hit.collider.gameObject;
        Debug.Log($"Planar interaction click hit: {hitObject.name}");

        if (hitObject.TryGetComponent(out UnityEngine.UI.Button button))
        {
            button.onClick.Invoke();
        }
        
        if (hitObject.TryGetComponent(out UnityEngine.UI.Toggle toggle))
        {
            toggle.isOn = !toggle.isOn;
        }

        if (hitObject.TryGetComponent(out IClickable clickable))
        {
            clickable.Click();
        }
        else if (CapHandler.FindFor(hitObject) is CapHandler capHandler)
        {
            // The cap (or another part of the container) was clicked rather than the container's own collider.
            capHandler.Click();
        }
        else
        {
            Debug.Log($"No clickable found on: {hitObject.name}");
        }
    }
    
    private Ray _lastClickRay;

    private bool RaycastCheck(out RaycastHit hit, float range, int layerMask)
    {
        
        Vector2 mousePos = Mouse.current.position.ReadValue();
        Camera cam = Camera.main;
        Vector3 screenPos = new Vector3(mousePos.x, mousePos.y,
            Vector3.Distance(plane.transform.position, cam.transform.position));
        Vector3 targetPosition = cam.ScreenToWorldPoint(screenPos);

        Vector3 targetDirection = targetPosition - POICam.transform.position;
        _lastClickRay = new Ray(POICam.transform.position, targetDirection);
        return Physics.Raycast(POICam.transform.position, targetDirection, out hit, range, layerMask, QueryTriggerInteraction.Ignore);
    }
}

[System.Serializable]
public class PlanarObject
{
    public GameObject AlignmentObject;
    public Vector3 AlignmentRotation;
    public Vector3 AlignmentPosition;
    public bool IsKinematic;
    public Vector3 AlignmentOffset;
    public ManipulateType ManipulationType;
    [FormerlySerializedAs("autoRotationEulers")] public Vector3 defaultRotationEulers;
    private Rigidbody _rb;

    public enum ManipulateType
    {
        ManualRotation,
        AutoRotate
    }
    
    public void SetAlignmentPositionAndRotation()
    {
        AlignmentPosition = AlignmentObject.transform.position + AlignmentOffset;
        AlignmentRotation = AlignmentObject.transform.rotation.eulerAngles;
        _rb = AlignmentObject.GetComponent<Rigidbody>();

        if (_rb == null)
        {
            Debug.LogWarning($"Alignment object {AlignmentObject.name} has no rigidbody!");
        }
    }

    public void ResetAlignmentPositionAndRotation()
    {
        AlignmentObject.transform.position = AlignmentPosition;
        AlignmentObject.transform.rotation = Quaternion.Euler(AlignmentRotation);
        _rb.isKinematic = IsKinematic;

    }
}
