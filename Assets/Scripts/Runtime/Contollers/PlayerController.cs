using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Handles first-person movement and camera rotation using Unity's new Input System.
/// Uses a CharacterController for movement and a child Camera for rotation.
/// In addition to the two required components, requires a child camera object.
/// </summary>
[RequireComponent(typeof(CharacterController), typeof(PlayerInput))]
public class PlayerController : MonoBehaviour
{

    public static PlayerController Instance;
    public PlayerInput PlayerInput{ get; private set; }
    
    private GameObject _camObj;
    private CharacterController _cc;

    private bool _canMove = false;
    private Vector2 _moveInput;
    
    private Transform _transform;
    private Vector3 _moveVec;
    private float _xRot;
    private float _curSpeed;
    
    [Header("Movement")]
    public float MoveSpeed = 5f;
    public float SprintSpeed = 7f;
    public float LookSensitivityHorizontal = 15f;
    public float LookSensitivityVertical = 13f;
    [SerializeField] private bool lockCursor = true;
    
    private InputAction _sprintAction;
    private InputAction _moveAction;
    private InputAction _lookAction;
    private InputAction _useAction;
    private InputAction _equipAction;
    private InputAction _scrollAction;
    private InputAction _screenMenuAction;
    private InputAction _exitAction;

    [Header("HUD/UI")] [SerializeField] private GameObject escapeMenu;
    private int lookingAtLayer;
    private bool _menuOpen = false;
    private bool _menuPrevCanMove = true;
    private CursorLockMode _menuPrevLockState = CursorLockMode.Locked;
    private bool _menuPrevCursorVisible = false;
    [SerializeField] private string menuActionMapName = "UI";
    private string _menuPrevActionMap = string.Empty;
    
    [Header("Grabbing")]
    // Grab point is center of screen, this value is how far from cameras forward dir should object grab towards
    [SerializeField] private float grabPointCameraDist = 3;
    [SerializeField] private float grabSphereCastRadius = 0.1f;
    [SerializeField] private float grabPointCameraDistMin = 0.5f;
    [SerializeField] private float grabPointCameraDistMax = 5f;
    [SerializeField] private float grabPointAdjustSpeed = 20f;
    [SerializeField] private float grabRange = 5.0f;
    // A held object chases its hold point by velocity in FixedUpdate (rendered with Rigidbody interpolation), so it moves
    // smoothly at any frame rate. Follow rate: share of the remaining gap closed per second; max speed stops a fast swing
    // from tunnelling through the bench.
    [SerializeField] private float grabFollowRate = 30f;
    [SerializeField] private float grabMaxSpeed = 25f;
    [SerializeField] private GameObject grabbedObjectShadow;
    [SerializeField] private float shadowVerticalOffset = 0.1f;
    
    private GrabbableObject grabbedObject;

    [Header("Equipping")]
    [SerializeField] private Transform handPosition;
    [SerializeField] private float equipDropSurfaceOffset = 0.02f;
    [SerializeField] private Vector3 equipHiddenPosition = new Vector3(10000f, -10000f, 10000f);
    private GameObject _equippedObject;
    private Rigidbody _equippedObjectRb;
    private bool _equippedWasKinematic;
    private bool _equippedWasUseGravity;
    private RigidbodyInterpolation _equippedInterpolation;
    private SnapObject _equippedSnapObject;
    private SnapZone _closestSnapZone;
    private GrabbableObject _equippedGrabbable;
    private bool _equippedRespawnIfDropped;
    private SnapZoneNew _activeSnapZoneNew;
    private readonly List<Collider> _equippedColliders = new();
    private readonly List<Renderer> _equippedRenderers = new();
    private float _equippedBottomOffset = 0f;
    private GameObject _equippedVisualClone;
    private Quaternion _equippedDropRotation = Quaternion.identity;

    private float _originalGrabPointCameraDist = 0f;
    
    private InputAction _clickAction;

    private float _verticalVelocity;

    private void Awake()
    {
        _transform = this.transform;
        
        PlayerInput = GetComponent<PlayerInput>();
        _sprintAction = PlayerInput.actions["Sprint"];
        _moveAction = PlayerInput.actions["Move"];
        _lookAction = PlayerInput.actions["Look"];
        _clickAction = PlayerInput.actions["Click"];
        _useAction = PlayerInput.actions["Use"];
        _equipAction = PlayerInput.actions["Equip"];
        _scrollAction = PlayerInput.actions["ObjectDistance"];

        // The action that opens/closes the menu (if present).
        _screenMenuAction = PlayerInput.actions.FindAction("ScreenMenu", true);
        // The action that should free the cursor (Exit/Escape). This does not toggle the menu.
        _exitAction = PlayerInput.actions.FindAction("Exit", true);

        
        _cc = GetComponent<CharacterController>();
        _camObj = GetComponentInChildren<Camera>().gameObject;

    }

    private void Start()
    {
        if (Instance == null) Instance = this;
        else
        {
            Debug.LogError("Multiple Player Controller Singletons!");
            Destroy(this);
        }
    }

    private void OnEnable()
    {
        if (lockCursor) HandleCursorLock(true);
        PlayerEvents.SetPlayerCanMove.AddListener(TogglePlayerCanMove);

        if (_screenMenuAction != null)
        {
            _screenMenuAction.performed += ToggleEscapeMenu;
        }

        if (_exitAction != null)
        {
            _exitAction.performed += FreeCursor;
        }
    }

    private void OnDisable()
    {
        if (lockCursor) HandleCursorLock(false);
        PlayerEvents.SetPlayerCanMove.RemoveListener(TogglePlayerCanMove);

        if (_screenMenuAction != null)
        {
            _screenMenuAction.performed -= ToggleEscapeMenu;
        }

        if (_exitAction != null)
        {
            _exitAction.performed -= FreeCursor;
        }
    }
    
    // Safety net: a player who drops through a gap in a room's floor colliders is put back on the last spot they
    // stood on, instead of falling forever (seen in MttAssay's room by the playtest driver, 2026-12-13).
    private Vector3 _lastGrounded;
    private bool _haveGrounded;

    private void KeepOnFloor()
    {
        if (_cc == null || !_cc.enabled) return;
        if (_cc.isGrounded)
        {
            _lastGrounded = transform.position;
            _haveGrounded = true;
        }
        else if (_haveGrounded && transform.position.y < _lastGrounded.y - 4f)
        {
            Debug.LogWarning($"[PlayerController] fell through the floor at {transform.position}; back to {_lastGrounded}");
            _cc.enabled = false;
            transform.position = _lastGrounded + Vector3.up * 0.3f;
            _cc.enabled = true;
        }
    }

    private void Update()
    {
        KeepOnFloor();
        // If cursor is unlocked (e.g. after pressing Exit/Escape), let the player click to regain control.
        if (!_canMove && !_menuOpen && Cursor.lockState != CursorLockMode.Locked && _clickAction != null && _clickAction.WasPressedThisFrame())
        {
            _canMove = true;
            HandleCursorLock(true);
        }

        if (_canMove)
        {
            FirstPersonMove();
            FirstPersonRotate();
            HandleEquipInput();
            HandleGrabInput();
            HandleGrabbedObjectShadow();
            HandleUse();
            HandleScroll();

            if (_equippedSnapObject != null)
            {
                DetectSnapZone();
                CheckIfShowAvailableZones(_equippedVisualClone != null ? _equippedVisualClone : _equippedObject);
            }

            if (_equippedGrabbable != null)
            {
                DetectSnapZoneNew();
            }
        }
        
        PlayerLookingAt();
        HandleUIClicks();
    }

    private void FixedUpdate()
    {
        HandleGrabbedObjectPinning();
    }

    /// <summary>Hover raycast: remembers the layer looked at, and shows the object's name at the bottom of the screen.</summary>
    private void PlayerLookingAt()
    {
        int layerMask = LayerMask.GetMask("Default", "UI", "Menu");
        if (!HoverRaycast(out RaycastHit hit, Mathf.Infinity, layerMask))
        {
            HoverName.Hide();
            lookingAtLayer = 0; // a stale "looking at UI" would keep blocking grab and equip
            return;
        }

        lookingAtLayer = hit.collider.gameObject.layer;

        bool show = GlobalOptions.Instance != null && GlobalOptions.Instance.ShowNamesOnHover && hit.distance <= grabRange * 2f;
        if (show) HoverName.Show(HoverName.For(hit.collider));
        else HoverName.Hide();
    }

    private void ToggleEscapeMenu(InputAction.CallbackContext ctx)
    {
        if (escapeMenu == null)
        {
            Debug.LogWarning($"No EscapePanel Referenced on PlayerController.cs! Coming from {this.gameObject}.");
            return;
        }

        bool nextActive = !escapeMenu.activeSelf;
        escapeMenu.SetActive(nextActive);

        if (nextActive)
        {
            _menuOpen = true;
            _menuPrevCanMove = _canMove;
            _menuPrevLockState = Cursor.lockState;
            _menuPrevCursorVisible = Cursor.visible;
            _menuPrevActionMap = PlayerInput != null && PlayerInput.currentActionMap != null
                ? PlayerInput.currentActionMap.name
                : string.Empty;

            _canMove = false;
            HandleCursorLock(false);
            if (PlayerInput != null && !string.IsNullOrWhiteSpace(menuActionMapName))
            {
                var map = PlayerInput.actions.FindActionMap(menuActionMapName, true);
                if (map != null)
                {
                    PlayerInput.SwitchCurrentActionMap(menuActionMapName);
                }
            }

            if (_screenMenuAction != null && !_screenMenuAction.enabled)
            {
                _screenMenuAction.Enable();
            }

            Debug.Log($"[ScreenMenu] Opened. Current map: {PlayerInput?.currentActionMap?.name}");
        }
        else
        {
            _menuOpen = false;
            _canMove = _menuPrevCanMove;
            Cursor.lockState = _menuPrevLockState;
            Cursor.visible = _menuPrevCursorVisible;
            if (PlayerInput != null && !string.IsNullOrWhiteSpace(_menuPrevActionMap))
            {
                var map = PlayerInput.actions.FindActionMap(_menuPrevActionMap, true);
                if (map != null)
                {
                    PlayerInput.SwitchCurrentActionMap(_menuPrevActionMap);
                }
            }

            Debug.Log($"[ScreenMenu] Closed. Current map: {PlayerInput?.currentActionMap?.name}");
        }
    }

    private void TogglePlayerCanMove(bool value)
    {
        _canMove = value;
    }

    private void FreeCursor(InputAction.CallbackContext ctx)
    {
        if (Cursor.lockState == CursorLockMode.None && Cursor.visible) return;
        _canMove = false;
        HandleCursorLock(false);
    }


    private void FirstPersonMove()
    {
        _moveInput = _moveAction.ReadValue<Vector2>();
        _curSpeed = _sprintAction.IsPressed() ? SprintSpeed : MoveSpeed;

        // Apply gravity over time
        if (_cc.isGrounded && _verticalVelocity < 0f)
            _verticalVelocity = -2f; // Small negative keeps grounded check stable
        else
            _verticalVelocity += Physics.gravity.y * Time.deltaTime;

        float moveX = _moveInput.x;
        float moveZ = _moveInput.y;
        Vector3 move = _transform.right * moveX + _transform.forward * moveZ;
        move.y = _verticalVelocity;

        _cc.Move(_curSpeed * Time.deltaTime * move);
    }
        
    /// <summary>
    /// Handles camera rotation based on mouse movement.
    /// Horizontal input rotates the entire player about the y axis
    /// Vertical input rotates the camera object about the x axis
    /// </summary>
    private void FirstPersonRotate()
    {

        if(PlayerInput.currentActionMap.name != "Player") return;

        Vector2 lookInput = _lookAction.ReadValue<Vector2>();

        float mouseX = lookInput.x * LookSensitivityHorizontal / 100;
        float mouseY = lookInput.y * LookSensitivityVertical / 100;

        _xRot -= mouseY;
        _xRot = Mathf.Clamp(_xRot, -90f, 90f);

        _camObj.transform.localRotation = Quaternion.Euler(_xRot, 0f, 0f);
        _cc.transform.Rotate(Vector3.up * mouseX);
    }

    private void HandleCursorLock(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void HandleScroll()
    {
        Vector2 scrollInput = _scrollAction.ReadValue<Vector2>();
        grabPointCameraDist += scrollInput.y * grabPointAdjustSpeed * Time.deltaTime;
        grabPointCameraDist = Mathf.Clamp(grabPointCameraDist, grabPointCameraDistMin, grabPointCameraDistMax);
        
        // if(scrollInput.x != 0) Debug.Log($"Scroll input: {scrollInput}");
    }
    
    private void HandleGrabInput()
    {
        // Handle grab/grab attempts
        if (_clickAction.WasPressedThisFrame())
        {
            if (grabbedObject != null)
            {
                Debug.LogWarning("Somehow trying to grab with object in hand.");
                return;
            }

            if (TryGrab())
            {
                grabbedObject.OnGrab();
                BeginGrabFollow();
                grabbedObjectShadow.SetActive(true);
                
                // Start at the picked object's depth so it doesn't jump toward the camera.
                _originalGrabPointCameraDist = grabPointCameraDist;
                grabPointCameraDist = Mathf.Clamp(Vector3.Distance(_camObj.transform.position, grabbedObject.transform.position),
                    grabPointCameraDistMin, grabPointCameraDistMax);

                PlayerEvents.PlayerGrabbedObject.Invoke(grabbedObject.gameObject);
            }
        }

        // Handle dropping
        if (_clickAction.WasReleasedThisFrame())
        {
            DropGrabbedObject();
        }
        
    }

    private void DropGrabbedObject()
    {
        //Debug.Log("Do Drop");
        if (grabbedObject == null) return;

        // Back to the object's own interpolation before OnDrop and any snap move it, so it doesn't blend into the snap.
        if (grabbedObject.rb != null)
        {
            grabbedObject.rb.interpolation = _grabbedInterpolation;
            grabbedObject.rb.collisionDetectionMode = _grabbedCollisionMode;
        }
        grabbedObject.OnDrop();
        grabbedObjectShadow.SetActive(false);

        PlayerEvents.PlayerDroppedObject.Invoke(grabbedObject.gameObject);

        grabPointCameraDist = _originalGrabPointCameraDist;
        grabbedObject = null;
    }

   

    private bool TryGrab()
    {
        // Attempt a precise raycast grab
        if (Physics.Raycast(_camObj.transform.position, _camObj.transform.forward, out RaycastHit hitInfo, grabRange, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
        {
            // A clickable part of a grabbable (a Petri dish lid, the plate's label edge) that the current step wants
            // clicked takes the click; hit.transform is the rigidbody's object, so without this the whole part is grabbed.
            // The same goes for such a part just behind a loose one lying on it (a paper towel dropped on the plate).
            if (StepClickTarget.WantsClick(hitInfo.collider) ||
                StepClickTarget.WantsClick(ClickThroughShell(new Ray(_camObj.transform.position, _camObj.transform.forward),
                    hitInfo, LayerMask.GetMask("Default", "UI", "Menu")).collider)) return false;
            if (hitInfo.transform.TryGetComponent(out GrabbableObject grabbable))
            {
                if (!grabbable.canGrab) return false;
                grabbedObject = grabbable;
                grabbedObject.canSnap = false;
                grabbedObject.inSnapPosition = false;
                grabbedObject.rb.useGravity = false;
                return true;
            }
            
        }

        if (lookingAtLayer == 5)
        {
            Debug.Log("No assistive raycast, player looking at UI");
            return false;
        }
        
        // Attempt a spherical grab, if we miss the first. Needs a separate layer mask that only checks for grabbables
        if (Physics.SphereCast(_camObj.transform.position, grabSphereCastRadius, _camObj.transform.forward, out RaycastHit hitInfoForgiving,
                grabRange, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
        {
            if (StepClickTarget.WantsClick(hitInfoForgiving.collider)) return false;
            if (hitInfoForgiving.transform.TryGetComponent(out GrabbableObject grabbable))
            {
                if (!grabbable.canGrab) return false;
                grabbedObject = grabbable;
                grabbedObject.canSnap = false;
                grabbedObject.inSnapPosition = false;
                grabbedObject.rb.useGravity = false;
                return true;
            }
            else
            {
                Debug.Log($"Assistive Raycast hit non-grabbable: {hitInfoForgiving.transform.gameObject.name}");
                return false;
            }
        }

        return false;
    }

    
    private void HandleEquipInput()
    {
        if (_equipAction == null || !_equipAction.WasPressedThisFrame())
            return;

        // If we're currently grabbing with mouse, let HandleUse handle this input.
        if (grabbedObject != null)
            return;

        if (_equippedObject != null)
        {
            UnEquip();
            return;
        }

        if (TryGetEquipTarget(out GameObject target))
        {
            Equip(target);
        }
    }

    private bool TryGetEquipTarget(out GameObject target)
    {
        target = null;

        if (lookingAtLayer == 5) // UI layer
        {
            Debug.Log("No assistive raycast, player looking at UI");
            return false;
        }

        if (Physics.Raycast(_camObj.transform.position, _camObj.transform.forward, out RaycastHit hitInfo, grabRange,
                LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
        {
            if (hitInfo.transform.TryGetComponent(out GrabbableObject grabbable) && grabbable.canEquip && !grabbable.broken)
            {
                target = hitInfo.transform.gameObject;
                return true;
            }
        }

        if (Physics.SphereCast(_camObj.transform.position, grabSphereCastRadius, _camObj.transform.forward, out RaycastHit hitInfoForgiving,
                grabRange, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
        {
            if (hitInfoForgiving.transform.TryGetComponent(out GrabbableObject grabbable) && grabbable.canEquip && !grabbable.broken)
            {
                target = hitInfoForgiving.transform.gameObject;
                return true;
            }

            Debug.Log($"Assistive Raycast hit non-equippable: {hitInfoForgiving.transform.gameObject.name}");
        }

        return false;
    }

    private void Equip(GameObject equipTarget)
    {
        if (equipTarget == null) return;
        if (handPosition == null)
        {
            Debug.LogWarning("[PlayerController] handPosition not set; cannot equip.");
            return;
        }
        if (!equipTarget.TryGetComponent(out Rigidbody equipTargetRb)) return;
        if (!equipTarget.TryGetComponent(out GrabbableObject grabScrip)) return;
        if (grabScrip.broken || !grabScrip.canEquip) return;

        if (grabbedObject != null)
            DropGrabbedObject();

        _equippedObject = equipTarget;
        _equippedObjectRb = equipTargetRb;
        _equippedGrabbable = grabScrip;

        _equippedWasKinematic = _equippedObjectRb.isKinematic;
        _equippedWasUseGravity = _equippedObjectRb.useGravity;
        // Interpolation would blend the object back from the hidden position after unequip,
        // so anything reading its transform that frame sees it thousands of units away.
        _equippedInterpolation = _equippedObjectRb.interpolation;
        _equippedObjectRb.interpolation = RigidbodyInterpolation.None;

        _equippedRespawnIfDropped = grabScrip.respawnIfDropped;
        grabScrip.respawnIfDropped = false;
        grabScrip.SetRespawnSuspended(true);
        grabScrip.inSnapPosition = false;
        grabScrip.canSnap = true;
        grabScrip.SetEquipped(true);

        if (!_equippedWasKinematic)
        {
            _equippedObjectRb.linearVelocity = Vector3.zero;
            _equippedObjectRb.angularVelocity = Vector3.zero;
        }
        _equippedObjectRb.useGravity = false;
        _equippedObjectRb.isKinematic = true;

        if (equipTarget.TryGetComponent(out SnapObject equipTargetSnapObject))
        {
            if (equipTargetSnapObject.snapZoneLinked != null)
            {
                equipTargetSnapObject.snapZoneLinked.objectSetInSnapZone = null;
                equipTargetSnapObject.snapZoneLinked = null;
            }
            _equippedSnapObject = equipTargetSnapObject;
        }

        Vector3 holdPosition = handPosition.position;
        Quaternion holdRotation = handPosition.rotation;
        if (equipTarget.TryGetComponent(out PickableObjectProperties properties))
        {
            holdPosition = handPosition.TransformPoint(properties.preferredHeldPosition);
            holdRotation = handPosition.rotation * properties.preferredHeldRotation;
        }
        if (grabScrip != null && grabScrip.useHandPose)
        {
            holdPosition = handPosition.TransformPoint(grabScrip.handLocalPosition);
            holdRotation = handPosition.rotation * Quaternion.Euler(grabScrip.handLocalEuler);
        }

        CreateEquipVisualClone(equipTarget, holdPosition, holdRotation);
        if (_equippedVisualClone != null && grabScrip != null)
        {
            Vector3 baseScale = equipTarget.transform.lossyScale;
            if (grabScrip.useHandPose)
            {
                _equippedVisualClone.transform.localScale = Vector3.Scale(baseScale, grabScrip.handLocalScale);
            }
            else
            {
                _equippedVisualClone.transform.localScale = baseScale;
            }
        }

        _equippedColliders.Clear();
        equipTarget.GetComponentsInChildren(true, _equippedColliders);
        _equippedColliders.RemoveAll(item => !item.enabled);
        foreach (Collider col in _equippedColliders)
            col.enabled = false;

        _equippedRenderers.Clear();
        equipTarget.GetComponentsInChildren(true, _equippedRenderers);
        _equippedRenderers.RemoveAll(item => !item.enabled);
        foreach (Renderer rend in _equippedRenderers)
            rend.enabled = false;


        _equippedBottomOffset = CalculateBottomOffset(equipTarget);
        _equippedDropRotation = grabScrip != null ? grabScrip.respawnRot : equipTarget.transform.rotation;

        equipTarget.transform.SetPositionAndRotation(equipHiddenPosition, equipTarget.transform.rotation);

        PlayerEvents.PlayerEquippedObject.Invoke(equipTarget);
    }

    private void UnEquip()
    {
        if (_equippedObject == null) return;

        if (_equippedObjectRb != null)
        {
            bool wasKinematicNow = _equippedObjectRb.isKinematic;
            if (wasKinematicNow)
            {
                _equippedObjectRb.isKinematic = false;
            }

            _equippedObjectRb.linearVelocity = Vector3.zero;
            _equippedObjectRb.angularVelocity = Vector3.zero;

            _equippedObjectRb.isKinematic = _equippedWasKinematic;

            if (!_equippedObject.GetComponent<TextPanel>())
            {
                _equippedObjectRb.useGravity = _equippedWasUseGravity;
            }
        }

        foreach (Collider col in _equippedColliders)
            col.enabled = true;

        foreach (Renderer rend in _equippedRenderers)
            rend.enabled = true;

        _equippedObject.transform.SetParent(null);

        bool snapped = false;
        if (_closestSnapZone != null && _equippedObject.TryGetComponent(out SnapObject snapObject) && _closestSnapZone.snapZoneActive)
        {
            snapObject.TrySnap(_closestSnapZone);
            snapped = true;
        }
        if (!snapped && _activeSnapZoneNew != null)
        {
            if (_activeSnapZoneNew.SnapNow(_equippedGrabbable))
            {
                ForceMoveEquippedTo(_activeSnapZoneNew.snapPoint);
                _activeSnapZoneNew.ClearPreview();
                snapped = true;
            }
            else
            {
                _activeSnapZoneNew.ClearPreview();
                _activeSnapZoneNew = null;
            }
        }
        if (!snapped)
        {
            float bottomOffset = CalculateBottomOffset(_equippedObject);
            if (bottomOffset <= 0f)
                bottomOffset = _equippedBottomOffset;

            Vector3 dropPosition = GetEquipDropPosition(bottomOffset);
            if (_equippedObjectRb != null)
            {
                _equippedObjectRb.position = dropPosition;
                _equippedObjectRb.rotation = _equippedDropRotation;
            }
            _equippedObject.transform.SetPositionAndRotation(dropPosition, _equippedDropRotation);
        }

        if (_equippedObjectRb != null && _equippedInterpolation != RigidbodyInterpolation.None)
            StartCoroutine(RestoreInterpolationAfterPhysicsStep(_equippedObjectRb, _equippedInterpolation));

        if (snapped && _equippedGrabbable != null)
        {
            _equippedGrabbable.SetCurrentPosAsRespawn();
        }

        PlayerEvents.PlayerUnquippedObject.Invoke(_equippedObject);

        if (_equippedVisualClone != null)
        {
            Destroy(_equippedVisualClone);
            _equippedVisualClone = null;
        }

        if (_activeSnapZoneNew != null)
        {
            _activeSnapZoneNew.ClearPreview();
            _activeSnapZoneNew = null;
        }

        if (_equippedGrabbable != null)
        {
            _equippedGrabbable.respawnIfDropped = _equippedRespawnIfDropped;
            _equippedGrabbable.SetRespawnSuspended(false);
            _equippedGrabbable.SetEquipped(false);
        }

        _equippedColliders.Clear();
        _equippedRenderers.Clear();
        _equippedObject = null;
        _equippedObjectRb = null;
        _equippedWasKinematic = false;
        _equippedWasUseGravity = false;
        _equippedSnapObject = null;
        _closestSnapZone = null;
        _equippedBottomOffset = 0f;
        _equippedDropRotation = Quaternion.identity;
        _equippedGrabbable = null;
        _equippedRespawnIfDropped = false;
    }

    private Vector3 GetEquipDropPosition(float bottomOffset)
    {
        float offset = bottomOffset + equipDropSurfaceOffset;

        if (Physics.Raycast(_camObj.transform.position, _camObj.transform.forward, out RaycastHit hitInfo, grabRange,
                LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
        {
            return hitInfo.point + Vector3.up * offset;
        }

        return _camObj.transform.position + _camObj.transform.forward * grabRange + Vector3.up * offset;
    }

    private float CalculateBottomOffset(GameObject target)
    {
        if (target == null) return 0f;
        if (!TryGetWorldBounds(target, out Bounds bounds)) return 0f;
        return Mathf.Max(0f, target.transform.position.y - bounds.min.y);
    }

    private bool TryGetWorldBounds(GameObject target, out Bounds bounds)
    {
        bounds = new Bounds();
        bool hasBounds = false;

        var colliders = target.GetComponentsInChildren<Collider>(true);
        foreach (var col in colliders)
        {
            if (col == null) continue;
            if (!hasBounds)
            {
                bounds = col.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(col.bounds);
            }
        }

        if (hasBounds) return true;

        var renderers = target.GetComponentsInChildren<Renderer>(true);
        foreach (var rend in renderers)
        {
            if (rend == null) continue;
            if (!hasBounds)
            {
                bounds = rend.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(rend.bounds);
            }
        }

        return hasBounds;
    }

    private void CreateEquipVisualClone(GameObject source, Vector3 worldPos, Quaternion worldRot)
    {
        if (source == null || handPosition == null) return;

        _equippedVisualClone = new GameObject($"{source.name}_EquippedVisual");
        _equippedVisualClone.transform.SetParent(handPosition, false);
        _equippedVisualClone.transform.SetPositionAndRotation(worldPos, worldRot);

        var sourceRoot = source.transform;
        var renderers = source.GetComponentsInChildren<Renderer>(true);
        foreach (var rend in renderers)
        {
            // Hidden parts (e.g. the conical tube's unused liquid layer) stay hidden in the hand.
            if (!rend.enabled || !rend.gameObject.activeInHierarchy) continue;

            var srcTransform = rend.transform;
            Matrix4x4 localMatrix = sourceRoot.worldToLocalMatrix * srcTransform.localToWorldMatrix;

            // LiquidVolume draws its surface at a world height taken from its own transform, so a
            // plain renderer copy would draw it relative to the hidden original and look empty.
            if (rend.TryGetComponent(out LiquidVolumeFX.LiquidVolume _))
            {
                CreateLiquidVisualClone(rend.gameObject, localMatrix);
                continue;
            }

            var child = new GameObject(srcTransform.name);
            child.transform.SetParent(_equippedVisualClone.transform, false);

            // Match local transform relative to source root
            child.transform.localPosition = localMatrix.GetColumn(3);
            child.transform.localRotation = localMatrix.rotation;
            child.transform.localScale = localMatrix.lossyScale;

            if (rend is SkinnedMeshRenderer skinned)
            {
                var skinnedClone = child.AddComponent<SkinnedMeshRenderer>();
                skinnedClone.sharedMesh = skinned.sharedMesh;
                skinnedClone.sharedMaterials = skinned.sharedMaterials;
                skinnedClone.updateWhenOffscreen = skinned.updateWhenOffscreen;
                skinnedClone.rootBone = _equippedVisualClone.transform;
            }
            else if (rend is MeshRenderer meshRend)
            {
                var srcFilter = srcTransform.GetComponent<MeshFilter>();
                if (srcFilter == null) continue;

                var dstFilter = child.AddComponent<MeshFilter>();
                dstFilter.sharedMesh = srcFilter.sharedMesh;

                var dstRend = child.AddComponent<MeshRenderer>();
                dstRend.sharedMaterials = meshRend.sharedMaterials;
                dstRend.shadowCastingMode = meshRend.shadowCastingMode;
                dstRend.receiveShadows = meshRend.receiveShadows;
                dstRend.lightProbeUsage = meshRend.lightProbeUsage;
                dstRend.reflectionProbeUsage = meshRend.reflectionProbeUsage;
            }

            SetLayerRecursively(child, LayerMask.NameToLayer("UI"));
        }
    }

    /// <summary>
    /// Copies a liquid with its own LiquidVolume so it computes its level from where it is held.
    /// </summary>
    private void CreateLiquidVisualClone(GameObject source, Matrix4x4 localMatrix)
    {
        var liquid = Instantiate(source, _equippedVisualClone.transform, false);
        liquid.name = source.name;
        liquid.transform.localPosition = localMatrix.GetColumn(3);
        liquid.transform.localRotation = localMatrix.rotation;
        liquid.transform.localScale = localMatrix.lossyScale;

        // Child renderers are copied by the main loop, so only this object's own renderer is kept.
        for (int i = liquid.transform.childCount - 1; i >= 0; i--)
            DestroyImmediate(liquid.transform.GetChild(i).gameObject);

        foreach (var component in liquid.GetComponents<Component>())
        {
            if (component is Transform || component is MeshFilter || component is Renderer ||
                component is LiquidVolumeFX.LiquidVolume)
                continue;
            if (component is Collider col) col.enabled = false;
            Destroy(component);
        }

        SetLayerRecursively(liquid, LayerMask.NameToLayer("UI"));
    }

    private void CheckIfShowAvailableZones(GameObject go)
    {
        if (go == null || !_equippedSnapObject) return;

        if (_equippedSnapObject.showAllAvailableSnaps)
        {
            foreach (SnapZone zone in _equippedSnapObject.snapZones)
            {
                if (zone.snapZoneActive)
                {
                    zone.ShowSnapVisual(go);
                }
            }
        }
    }

    private void DetectSnapZone()
    {
        RaycastHit[] hits = RaycastCheckAll(grabRange);

        SnapZone[] availableSnapZones = _equippedSnapObject.snapZones;
        HashSet<SnapZone> hitSnapZones = new();

        float closestDistance = Mathf.Infinity;
        _closestSnapZone = null;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.TryGetComponent(out SnapZone snapZone))
            {
                if (snapZone.objectSetInSnapZone != null || snapZone.snapZoneActive == false) continue;

                hitSnapZones.Add(snapZone);

                float distance = Vector3.Distance(_camObj.transform.position, hit.point);
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    _closestSnapZone = snapZone;
                }
            }
        }

        foreach (SnapZone snapZone in availableSnapZones)
        {
            bool wasHit = hitSnapZones.Contains(snapZone);
            if (wasHit)
            {
                GameObject snapSource = _equippedVisualClone != null ? _equippedVisualClone : _equippedObject;
                snapZone.ShowSnapVisual(snapSource);
            }
            else
            {
                if (_equippedSnapObject.showAllAvailableSnaps)
                    continue;

                snapZone.RemoveCloneRender();
            }
        }
    }

    private void DetectSnapZoneNew()
    {
        SnapZoneNew hitZone = null;
        var hits = Physics.RaycastAll(_camObj.transform.position, _camObj.transform.forward, grabRange,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        if (hits.Length > 0)
        {
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                var zones = hit.collider.GetComponentsInParent<SnapZoneNew>();
                if (zones == null || zones.Length == 0) continue;

                foreach (var zone in zones)
                {
                    if (_equippedGrabbable != null && zone.CanSnap(_equippedGrabbable))
                    {
                        hitZone = zone;
                        break;
                    }
                }

                if (hitZone != null) break;
            }
        }

        if (hitZone != null && _equippedGrabbable != null && hitZone.CanSnap(_equippedGrabbable))
        {
            if (_activeSnapZoneNew != hitZone)
            {
                _activeSnapZoneNew?.ClearPreview();
                _activeSnapZoneNew = hitZone;
            }

            _activeSnapZoneNew.PreviewSnap(_equippedGrabbable, _equippedVisualClone);
        }
        else
        {
            if (_activeSnapZoneNew != null)
            {
                _activeSnapZoneNew.ClearPreview();
                _activeSnapZoneNew = null;
            }
        }
    }

    private void ForceMoveEquippedTo(Transform target)
    {
        if (target == null || _equippedObject == null) return;

        if (_equippedObjectRb != null)
        {
            _equippedObjectRb.position = target.position;
            _equippedObjectRb.rotation = target.rotation;

            if (!_equippedObjectRb.isKinematic)
            {
                _equippedObjectRb.linearVelocity = Vector3.zero;
                _equippedObjectRb.angularVelocity = Vector3.zero;
            }
        }

        // Keep the transform in step with the rigidbody so code that runs before the next physics step sees the real position.
        _equippedObject.transform.SetPositionAndRotation(target.position, target.rotation);
    }

    private IEnumerator RestoreInterpolationAfterPhysicsStep(Rigidbody rb, RigidbodyInterpolation interpolation)
    {
        yield return new WaitForFixedUpdate();
        if (rb == null) yield break;

        // Equipped again before the physics step: hand the setting to the next unequip instead.
        if (rb == _equippedObjectRb)
            _equippedInterpolation = interpolation;
        else
            rb.interpolation = interpolation;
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

    private RigidbodyInterpolation _grabbedInterpolation;
    private CollisionDetectionMode _grabbedCollisionMode;
    private Vector3 _lastGrabTarget;
    private bool _hasGrabTarget;

    private Vector3 GrabTargetPosition() =>
        _camObj.transform.position + _camObj.transform.forward * grabPointCameraDist;

    /// <summary>Called on a successful grab: smooth rendering while held, chase starts from the current hold point.</summary>
    private void BeginGrabFollow()
    {
        Rigidbody rb = grabbedObject.rb;
        if (rb == null) return;
        _grabbedInterpolation = rb.interpolation;
        _grabbedCollisionMode = rb.collisionDetectionMode;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; // fast swings stop at the bench, not inside it
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        _hasGrabTarget = false;
    }

    /// <summary>
    /// FixedUpdate: sets the held object's velocity so it closes on the hold point in front of the camera, plus the hold
    /// point's own motion (so walking or turning doesn't leave it trailing). Collisions still stop it at the bench.
    /// </summary>
    private void HandleGrabbedObjectPinning()
    {
        if (grabbedObject == null || grabbedObject.rb == null) return;
        Rigidbody rb = grabbedObject.rb;
        if (rb.isKinematic) return;

        float dt = Time.fixedDeltaTime;
        Vector3 target = GrabTargetPosition();
        Vector3 targetVelocity = _hasGrabTarget ? (target - _lastGrabTarget) / dt : Vector3.zero;
        _lastGrabTarget = target;
        _hasGrabTarget = true;

        float rate = Mathf.Min(grabFollowRate, 1f / dt);
        Vector3 velocity = (target - rb.position) * rate + targetVelocity;
        rb.linearVelocity = Vector3.ClampMagnitude(velocity, grabMaxSpeed);
        rb.angularVelocity = Vector3.zero;
    }

    private void HandleGrabbedObjectShadow()
    {
        if (grabbedObject == null) return;
        
        if (Physics.Raycast(grabbedObject.gameObject.transform.position, Vector3.down, out RaycastHit hitInfo, grabRange, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
        {
            var hitPos = hitInfo.point;
            hitPos.y += shadowVerticalOffset;
            grabbedObjectShadow.transform.position = hitPos;
        }
    }

    private void HandleUIClicks()
    {
        if (grabbedObject != null) return;
        
        if (_clickAction.WasPressedThisFrame())
        {
            UIClick();
        }
    }

    private void HandleUse()
    {
        if (_useAction.WasPressedThisFrame() && grabbedObject != null)
        {
            PlayerEvents.PlayerUsedObject.Invoke(grabbedObject.gameObject);
        }

        if (_useAction.WasReleasedThisFrame() && grabbedObject != null)
        {
            PlayerEvents.PlayerStoppedUsingObject.Invoke(grabbedObject.gameObject);
        }
    }
    
    
    private void UIClick()
    {
        int layerMask = LayerMask.GetMask("Default", "UI", "Menu");
        if (!RaycastCheck(out RaycastHit hit, Mathf.Infinity, layerMask)) return;
        bool playerClicked = false;

        var ray = new Ray(_camObj.transform.position, _camObj.transform.forward);
        GameObject hitObject = ClickThroughShell(ray, hit, layerMask).collider.gameObject;

        if (hitObject.TryGetComponent(out UnityEngine.UI.Button button))
        {
            if (button.interactable)
            {
                Debug.Log("Interacting with interactable button");
                button.onClick.Invoke();
                playerClicked = true;
            }
            else
            {
                Debug.LogWarning($"Interacting with non-interactable button for compatibility. Ensure {hitObject} is properly configured!");
                // button.onClick.Invoke();
                // playerClicked = true; 
            }
            
            
        }
        if (hitObject.TryGetComponent(out UnityEngine.UI.Toggle toggle))
        {
            Debug.Log("Player Clicked Toggle Object");
            toggle.isOn = !toggle.isOn;
            playerClicked = true;
        }
        
        if (hitObject.TryGetComponent(out IClickable clickable))
        {
            clickable.Click();
            playerClicked = true;
            
        }

        if (playerClicked)
        {
            PlayerEvents.PlayerClickedObject.Invoke(hitObject);
        }
    }
    
    /// <summary>
    /// A button or knob often sits inside the box collider of the device it belongs to (the power supply's Run button,
    /// the inflation bulb's valve). When the ray's first hit isn't clickable, a clickable part just behind that surface
    /// takes the click instead.
    /// </summary>
    public static RaycastHit ClickThroughShell(Ray ray, RaycastHit first, int layerMask, float depth = 0.15f)
    {
        if (first.collider.GetComponent<IClickable>() != null || first.collider.GetComponent<UnityEngine.UI.Button>() != null ||
            first.collider.GetComponent<UnityEngine.UI.Toggle>() != null)
            return first;
        RaycastHit best = first;
        float bestDistance = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(ray, first.distance + depth, layerMask, QueryTriggerInteraction.Ignore))
        {
            if (h.distance < bestDistance && h.collider.GetComponent<IClickable>() != null)
            {
                best = h;
                bestDistance = h.distance;
            }
        }
        return best;
    }

    private bool RaycastCheck(out RaycastHit hit, float range, int layerMask)
    {
        return Physics.Raycast(_camObj.transform.position, _camObj.transform.forward, out hit, range, layerMask, QueryTriggerInteraction.Ignore);
    }

    private bool HoverRaycast(out RaycastHit hit, float range, int layerMask)
    {
        bool poiCursorMode =
            PlayerInput?.currentActionMap?.name == "Planar Interaction" &&
            Cursor.lockState == CursorLockMode.None &&
            Cursor.visible &&
            Mouse.current != null;

        if (poiCursorMode)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
                return Physics.Raycast(ray, out hit, range, layerMask, QueryTriggerInteraction.Ignore);
            }
        }

        return Physics.Raycast(_camObj.transform.position, _camObj.transform.forward, out hit, range, layerMask, QueryTriggerInteraction.Ignore);
    }

    private RaycastHit[] RaycastCheckAll(float range)
    {
        return Physics.RaycastAll(
            _camObj.transform.position, 
            _camObj.transform.forward, 
            range, 
            Physics.DefaultRaycastLayers, // No LayerMask required
            QueryTriggerInteraction.Collide // Detect trigger colliders (SnapZones)
        );
    }
    
}
