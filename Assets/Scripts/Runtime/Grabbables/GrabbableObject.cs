using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit;
using Unity.Mathematics;
using TMPro;

/// <summary>
/// Defines a versatile, grabbable object for player interaction
/// This component handles a wide range of behaviors including:
/// - A comprehensive respawn system triggered by floor collisions or falling below a height threshold.
/// - An optional "breakable" system where the object can fracture into pieces and repair itself.
/// - Management of the object's Rigidbody state (e.g., kinematic on drop/respawn).
/// - Audio feedback for collisions and breaking.
/// - A billboarded text label to display the object's name.
/// </summary>
public class GrabbableObject : MonoBehaviour
{
    public Vector3 respawnPos;
    public Quaternion respawnRot;
    public bool sequenceObject;

    [Tooltip("Currently objects only break when being dropped on the floor")]
    public bool breakable = false;
    public bool broken = false;

    [Header("Respawn Settings")]
    public bool floorCollision = true;
    public float onFloorDurationUntilRespawn = 1.0f;
    public bool respawnIfDropped = false;
    [Tooltip("Seconds to ignore floor collisions after respawn/repair to prevent loops.")]
    [SerializeField] private float floorCollisionGraceSeconds = 0.25f;

    [Tooltip("Continuous check for height threshold; use sparingly")]
    public bool belowHeightThreshold = false;
    public float heightThreshold;
    public bool foundBelowHeight = false;

    [Header("Physics Settings")]
    [SerializeField] private bool kinematicBeforeGrab = false;
    [SerializeField] private bool kinematicOnDrop = false;
    [SerializeField] private bool kinematicOnRespawn = false;

    [Header("Fracture & Audio")]
    [SerializeField] private List<GameObject> fracturedPieces;
    [SerializeField] private AudioSource breakSoundAudioSource;
    [SerializeField] private AudioClip breakSoundAudioClip;
    [SerializeField] private AudioClip collisionAudioClip;
    [SerializeField] private float collisionMinVol = 0.5f;
    [SerializeField] private float collisionMaxVol = 1.0f;
    [SerializeField] private float breakSoundVol = 1.0f;
    [SerializeField] private float exposiveForceOnFracture = 5.0f;

    [Header("Helper References")]
    public string objectName = "NAME";
    public bool displayText;
    
    private GameObject billboardedNameObject;
    private TextMeshProUGUI billboardTMPRef;
    

    private IEnumerator _respawnCoroutine;
    [FormerlySerializedAs("_rb")] public Rigidbody rb;
    private List<MeshRenderer> _meshRenderers;
    private List<MeshCollider> _meshColliders;
    private float _ignoreFloorCollisionUntil = 0f;
    private bool _breakArmed = false;
    private bool _respawnQueued = false;
    private bool _respawnSuspended = false;
    

    private Quaternion _initialRotation;
    [SerializeField] private Transform _playerTransform;

    public bool canGrab = true;
    public bool canEquip = true;
    [Header("Outline")]
    public bool useOutlineShader = true;
    
    [Header("Hand Pose")]
    public bool useHandPose = false;
    public Vector3 handLocalPosition = Vector3.zero;
    public Vector3 handLocalEuler = Vector3.zero;
    public Vector3 handLocalScale = Vector3.one;

    [Header("Snapping")]
    public bool canSnap = false;
    public bool inSnapPosition = true;

    private bool _grabbed;
    /// <summary>Set by PlanarObjectInteractor while the part is dragged in a close-up view.</summary>
    [System.NonSerialized] public bool heldInCloseUp;

    // On PC, a part that isn't in the player's hand never needs to move fast: a bump from a held part, the push out of
    // an overlap after a snap, or a flick of the mouse on release would otherwise send it flying across the lab.
    private const float MaxLooseHorizontalSpeed = 2.5f;
    private const float MaxLooseUpwardSpeed = 1.5f;
    private const float MaxLooseAngularSpeed = 12f;
    private bool _equipped;
    

    public void SetNameTextReferences(GameObject prefabObject)
    {
        billboardedNameObject = prefabObject;
        billboardTMPRef = prefabObject.GetComponentInChildren<TextMeshProUGUI>();

        // The Menu layer is drawn only by the player's MenuCamera overlay, so labels render on top of objects.
        int menuLayer = LayerMask.NameToLayer("Menu");
        if (menuLayer >= 0)
        {
            foreach (Transform t in prefabObject.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = menuLayer;
        }
        
        if(billboardTMPRef != null)
            billboardTMPRef.text = objectName;
        else
        {
            Debug.LogWarning("Grabbable Object has no billboarded text reference!");
        }
    }

    private void OnEnable()
    {
        PlayerEvents.ShowObjectNames.AddListener(ToggleNameText);
    }

    private void OnDisable()
    {
        PlayerEvents.ShowObjectNames.RemoveListener(ToggleNameText);
    }

    private void Start()
    {

        if (breakSoundAudioSource == null)
        {
            breakSoundAudioSource = GetComponent<AudioSource>();

            if (breakSoundAudioSource == null)
            {
                breakSoundAudioSource = gameObject.AddComponent<AudioSource>();
                Debug.LogWarning($"GrabbableObject missing default AudioSource ({this.gameObject.name})");
            }
        }

        if (respawnPos == Vector3.zero)
        {
            //Debug.LogWarning($"{name} has no respawn position set! Using initial position.");
            respawnPos = transform.position;
        }

        respawnRot = transform.rotation;


        rb = GetComponent<Rigidbody>();
        _meshRenderers = new List<MeshRenderer>(GetComponentsInChildren<MeshRenderer>());
        _meshColliders = new List<MeshCollider>(GetComponentsInChildren<MeshCollider>());
        _initialRotation = transform.rotation;

        _playerTransform = GameManager.Instance.playerTransform;
        
        if (GameManager.Instance.IsVR)
        {
            rb.freezeRotation = false;
        }

        if (useOutlineShader)
        {
            if (!TryGetComponent<GrabbableOutline>(out _))
            {
                gameObject.AddComponent<GrabbableOutline>();
            }
        }
        else
        {
            if (TryGetComponent(out GrabbableOutline outline))
            {
                outline.enabled = false;
            }
        }
    }

    void Update()
    {
        if(displayText)
        {
            if (billboardedNameObject != null)
            {
                billboardedNameObject.transform.position = transform.position;
            }
            else
            {
                Debug.LogError($"Trying to display name on {this.name} with no billboardedNameObject reference!");
                return;
            }
            
            // Face the camera rather than the player's body, so labels stay level and readable,
            // including in the hood view where the camera is away from the player.
            Camera cam = Camera.main;
            if (cam != null)
            {
                billboardedNameObject.transform.rotation =
                    Quaternion.LookRotation(-cam.transform.forward, cam.transform.up);
            }
            else if (_playerTransform != null)
            {
                billboardedNameObject.transform.LookAt(_playerTransform);
            }
            else
            {
                _playerTransform = GameManager.Instance.playerTransform;
            }
        }
    }

    private void FixedUpdate()
    {
        ClampLooseVelocity();
        // Safety net for parts without a height check: anything that fell through the floor (the Extraction weigh boat
        // dropped on the floor did) comes back to its start instead of being lost for the rest of the lab.
        // Equipped parts are parked at -10,000 on purpose, so they are skipped.
        if (!_equipped && !_grabbed && transform.position.y < -3f && transform.position.y > -5000f)
        {
            Debug.Log($"{name} fell through the floor; respawning");
            Respawn();
            return;
        }
        if (_respawnSuspended) return;

        if (belowHeightThreshold)
            CheckHeight();

        if (respawnIfDropped)
        {
            if (_respawnQueued && !_grabbed)
            {
                _respawnQueued = false;
                Respawn(); 
            }
            
        }
    }

    private void ClampLooseVelocity()
    {
        if (rb == null || rb.isKinematic || _grabbed || _equipped || heldInCloseUp) return;
        if (GameManager.Instance != null && GameManager.Instance.IsVR) return; // VR throws are real throws
        Vector3 v = rb.linearVelocity;
        Vector3 flat = new Vector3(v.x, 0f, v.z);
        bool changed = false;
        if (flat.sqrMagnitude > MaxLooseHorizontalSpeed * MaxLooseHorizontalSpeed)
        {
            flat = flat.normalized * MaxLooseHorizontalSpeed;
            changed = true;
        }
        float up = v.y;
        if (up > MaxLooseUpwardSpeed) { up = MaxLooseUpwardSpeed; changed = true; }
        if (changed) rb.linearVelocity = new Vector3(flat.x, up, flat.z);
        if (rb.angularVelocity.sqrMagnitude > MaxLooseAngularSpeed * MaxLooseAngularSpeed)
            rb.angularVelocity = rb.angularVelocity.normalized * MaxLooseAngularSpeed;
    }

    public void ToggleNameText(bool value)
    {
        displayText = value;
        // Objects that start inactive (e.g. the XTT Solution) miss the label PlayerGuidanceManager
        // hands out at scene start, so make one the first time it is needed.
        if (billboardedNameObject == null && PlayerGuidanceManager.Instance != null)
            PlayerGuidanceManager.Instance.CreateNameText(this);
        if (billboardedNameObject != null)
            billboardedNameObject.SetActive(value);
    }

    public virtual void OnGrab()
    {
        rb.isKinematic = false;

        this.transform.rotation = Quaternion.Euler(Vector3.zero);
        
        gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
        _grabbed = true;
        _breakArmed = false;
    }

    public virtual void OnDrop()
    {
        canSnap = true;
        if (kinematicOnDrop && !rb.isKinematic)
            rb.isKinematic = true;
        
        gameObject.gameObject.layer = LayerMask.NameToLayer("Default");
        rb.useGravity = true;
        _grabbed = false;
        _breakArmed = true;
        _respawnQueued = respawnIfDropped;
    }

    public void SetRespawnPoint(Vector3 newRespawnPoint)
    {
        respawnPos = newRespawnPoint;
        
    }

    public void SetCurrentPosAsRespawn()
    {
        respawnPos = transform.position;
        respawnRot = transform.rotation;
    }

    public void SetRespawnIfDropped(bool value)
    {
        respawnIfDropped = value;
    }

    public void Respawn()
    {
        Debug.Log($"{name} respawning!");
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = respawnPos;
            rb.rotation = respawnRot;
            rb.Sleep();
        }
        // A sleeping body may not publish its new pose before the next height check.
        transform.SetPositionAndRotation(respawnPos, respawnRot);
        foundBelowHeight = false;
        if (kinematicOnRespawn) rb.isKinematic = true;
        _ignoreFloorCollisionUntil = Time.time + floorCollisionGraceSeconds;
        _breakArmed = false;
    }

    private void OnCollisionEnter(Collision other)
    {
        if (_respawnSuspended) return;
        if (!floorCollision) return;
        if (Time.time < _ignoreFloorCollisionUntil) return;

        if (other.gameObject.CompareTag("Floor"))
        {
            if (breakable && _breakArmed) Break();

            RestartRespawnCoroutine(onFloorDurationUntilRespawn);
        }
        else
        {
            // A part switched on mid-frame can collide before its Start has assigned the audio source.
            if (breakSoundAudioSource == null || rb == null) return;
            breakSoundAudioSource.clip = collisionAudioClip;
            breakSoundAudioSource.volume = Mathf.Min(collisionMaxVol, rb.linearVelocity.magnitude);
            breakSoundAudioSource.volume = Mathf.Max(collisionMinVol, rb.linearVelocity.magnitude);
            breakSoundAudioSource.Play();
            //Debug.Log($"Grabbable: {this.gameObject.name} collied with {other.gameObject.name}, velocity: {rb.linearVelocity}, velocity magnitude: {rb.linearVelocity.magnitude}");
        }
    }

    private void CheckHeight()
    {
        if (_respawnSuspended) return;
        if (foundBelowHeight || transform.position.y >= heightThreshold)
            return;
        if (_equipped) return; // Objects that are equipped are set to -10,000

        foundBelowHeight = true;
        RestartRespawnCoroutine(onFloorDurationUntilRespawn);
    }

    private void RestartRespawnCoroutine(float duration)
    {
        if (_respawnSuspended) return;
        Debug.Log($"Respawning {this.gameObject}");
        if (_respawnCoroutine != null)
            StopCoroutine(_respawnCoroutine);

        _respawnCoroutine = WaitAndRespawn(duration);
        StartCoroutine(_respawnCoroutine);
    }

    private IEnumerator WaitAndRespawn(float duration)
    {
        Debug.Log("WaitAndRespawn started.");
        yield return new WaitForSecondsRealtime(duration);

        // Move first, then repair so we don't re-enable colliders while still on the floor.
        Respawn();
        if (breakable) Repair();
    }

    public void SetRespawnSuspended(bool value)
    {
        _respawnSuspended = value;
        if (value)
        {
            foundBelowHeight = false;
            _respawnQueued = false;
            if (_respawnCoroutine != null)
            {
                StopCoroutine(_respawnCoroutine);
                _respawnCoroutine = null;
            }
        }
    }

    private void Break()
    {
        if (broken) return;
        broken = true;

        foreach (var col in _meshColliders)
            col.enabled = false;

        var linVel = rb.linearVelocity;
        rb.isKinematic = true;

        foreach (var rend in _meshRenderers)
            rend.enabled = false;

        if (breakSoundAudioSource && breakSoundAudioClip)
        {
            breakSoundAudioSource.clip = breakSoundAudioClip;
            breakSoundAudioSource.volume = breakSoundVol;
            breakSoundAudioSource.Play();
        }

        foreach (var piece in fracturedPieces)
        {
            piece.transform.SetParent(null);
            piece.SetActive(true);

            if (piece.TryGetComponent(out Rigidbody pieceRb))
            {
                pieceRb.linearVelocity += linVel;
                pieceRb.AddExplosionForce(exposiveForceOnFracture, gameObject.transform.position, 0.5f);
                
            }
        }

        PlayerEvents.PlayerBrokeObject.Invoke(gameObject);
    }

    private void Repair()
    {
        foreach (var col in _meshColliders)
            col.enabled = true;

        rb.isKinematic = false;

        foreach (var rend in _meshRenderers)
            rend.enabled = true;

        foreach (var piece in fracturedPieces)
        {
            piece.transform.SetParent(transform);
            piece.SetActive(false);
            piece.transform.localPosition = Vector3.zero;
            piece.transform.localRotation = Quaternion.identity;
        }

        broken = false;
        _breakArmed = false;
        PlayerEvents.PlayerObjectRepaired.Invoke(gameObject);
    }

    public void SetKinematicBeforeGrab(bool isKinematic) => kinematicBeforeGrab = isKinematic;
    public bool GetKinematicBeforeGrab() => kinematicBeforeGrab;
    public bool GetKinematicOnDrop() => kinematicOnDrop;
    public Quaternion GetInitialRotation() => _initialRotation;

    public void EnableGrab(bool enable)
    {
        Debug.Log($"GrabbableObject: {gameObject.name} canGrab set to {enable}");
        canGrab = enable;

        if (!GameManager.Instance.IsVR) return;

        if (TryGetComponent(out XRGrabInteractable grabInteractable))
        {
            Debug.Log($"Found XRGrabInteractable (enabled={grabInteractable.enabled}, activeInHierarchy={grabInteractable.gameObject.activeInHierarchy})");
            grabInteractable.enabled = canGrab; // toggles grabbing even if it was previously disabled
            if (!canGrab && grabInteractable.isSelected && grabInteractable.interactionManager != null)
            {
                // force release if currently selected
                grabInteractable.interactionManager.SelectExit(grabInteractable.firstInteractorSelecting, grabInteractable);
            }
        }
        else
        {
            Debug.Log("No XRGrabInteractable component found.");
        }
    }

    public void EnableEquip(bool enable)
    {
        canEquip = enable;
    }

    public void SetEquipped(bool isEquipped)
    {
        _equipped = isEquipped;
    }
}
