using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices.WindowsRuntime;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Events;
using Random = UnityEngine.Random;

public class SnapZoneNew : MonoBehaviour
{
    public List<GrabbableObject> snappableGrabbables;
    public Transform snapPoint;
    public Material SnapMaterial;
    public bool SnapZoneActive = true;
    
    
    // For debug purposes only, don't drag and drop in editor
    [SerializeField] private GrabbableObject snapCandidate;
    [SerializeField] private GameObject clone;
    [SerializeField] private GrabbableObject snappedObject;
    public GrabbableObject SnappedObject => snappedObject;
    [SerializeField] private bool previewFromRenderOnly = false;
    
    
    [SerializeField] private bool kinematicOnSnap = true;
    
    [SerializeField] private bool squashStretchOnSnap = true;
    
    [SerializeField] private bool spawnParticlesOnSnap = true;
    [SerializeField] private GameObject onSnapParticlePrefab;
    [SerializeField] private ParticleRotationType particleRotationType = ParticleRotationType.WorldUp;
    [SerializeField] private Vector3 particlePositionLocalOffset = Vector3.zero;
    [SerializeField] private float particleSpawnRadius = 0.19f;
    
    [SerializeField] private bool playAudioEffectOnSnap = true;
    [SerializeField] private AudioClip onSnapAudioClip;

    [SerializeField] private UnityEvent OnSnap = new UnityEvent();

    private ParticleSystem _particleSystem;
    private AudioSource _audioSource;
    private bool _initialized;

    private enum ParticleRotationType
    {
        SnapZoneObject,
        SnapPointObject,
        WorldUp
    }
    
    private void Start()
    {
        if (onSnapParticlePrefab == null)
        {
            Debug.LogWarning($"onSnapParticlePrefab for SnapZone attached to {this.gameObject.name} is null");
            return;
        }

        SetupParticleSystem();
        SetupAudioEffects();
        _initialized = true;
    }

    private void OnEnable()
    {
        PlayerEvents.PlayerGrabbedObject.AddListener(ClearSnapped);
        PlayerEvents.PlayerEquippedObject.AddListener(ClearSnapped);
    }

    private void OnDisable()
    {
        PlayerEvents.PlayerGrabbedObject.RemoveListener(ClearSnapped);
        PlayerEvents.PlayerEquippedObject.RemoveListener(ClearSnapped);
    }

    private void ClearSnapped(GameObject grabbedObject)
    {
        if (snappedObject != null && grabbedObject == snappedObject.gameObject)
        {
            snappedObject = null;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!SnapZoneActive) return;
        var tmp = other.GetComponent<GrabbableObject>();

        if (tmp == null) return;
        if (tmp.inSnapPosition) return;

        if (snappableGrabbables.Contains(tmp))
        {
            snapCandidate = tmp;
        }
    }

    // Handle edge cases
    
    private void OnTriggerStay(Collider other)
    {
        if (!SnapZoneActive) return;
        if (snapCandidate != null) return;
        
        var tmp = other.GetComponent<GrabbableObject>();

        if (tmp == null) return;
        if (tmp.inSnapPosition) return;

        if (snappableGrabbables.Contains(tmp)) snapCandidate = tmp;
    }

    private void OnTriggerExit(Collider other)
    {
        if (!SnapZoneActive) return;
        if (snapCandidate == null) return;
        if (other.gameObject == snapCandidate.gameObject) snapCandidate = null;
        Destroy(clone);
        clone = null;

        if (snappedObject == null) return;
        if (other.gameObject == snappedObject.gameObject) snappedObject = null;
    }

    void FixedUpdate()
    {
        if (!_initialized) return;
        if (!SnapZoneActive) return;
        TrySnap(snapCandidate);
        HandleClone();
    }

    void SetupParticleSystem()
    {
        Quaternion particleSystemRotation = Quaternion.identity;
        Vector3 particleSystemPos = snapPoint.position;
        var OffsetY = snapPoint.TransformDirection(Vector3.up) * particlePositionLocalOffset.y;
        // Debug.Log($"OffsetY: {OffsetY}");
        particleSystemPos += OffsetY;
        
        switch (particleRotationType)
        {
            case (ParticleRotationType.SnapPointObject):
                particleSystemRotation = snapPoint.rotation;
                break;
            case (ParticleRotationType.SnapZoneObject):
                particleSystemRotation = gameObject.transform.rotation;
                break;
            case (ParticleRotationType.WorldUp):
                particleSystemRotation = Quaternion.identity;
                break;
        }
        
        _particleSystem = Instantiate(onSnapParticlePrefab, particleSystemPos, particleSystemRotation)
            .GetComponent<ParticleSystem>();


        ParticleSystem.ShapeModule newShape = _particleSystem.shape;
        ParticleSystemShapeType coneShape = ParticleSystemShapeType.Cone;
        newShape.shapeType = coneShape;
        newShape.radius = particleSpawnRadius;

    }

    void SetupAudioEffects()
    {
        if (_audioSource == null)
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.clip = onSnapAudioClip;
            _audioSource.outputAudioMixerGroup = GlobalOptions.Instance?.SFXMixerGroup;
        }
        else
        {
            _audioSource = GetComponent<AudioSource>();
        }
    }
    
    bool TrySnap(GrabbableObject snapObj)
    {
        if (snapCandidate == null) return false;
        if (previewFromRenderOnly) return false;
        if (!snapObj.canSnap) return false;
        
        Debug.Log("Doing snap");
        if (kinematicOnSnap) snapCandidate.rb.isKinematic = true;
        
        
        snapCandidate.transform.position = snapPoint.position;
        snapCandidate.transform.rotation = snapPoint.rotation;
        
        if (squashStretchOnSnap)
            VFXScaleEffects.Instance.SquashStretchGameObject(snapCandidate.gameObject);

        if (spawnParticlesOnSnap)
        {
            _particleSystem.Play();
        }

        if (playAudioEffectOnSnap)
        {
            _audioSource.pitch = Random.Range(0.5f, 0.85f);
            _audioSource.Play();
        }
        
        
        snapObj.inSnapPosition = true;
        Destroy(clone);
        clone = null;
        snappedObject = snapObj;
        snapCandidate = null;
        OnSnap.Invoke();
        // Publish after committing the snap. The next step may inspect the zone or unlock the object.
        PlayerEvents.PlayerSnappedObject.Invoke(snapObj.gameObject, this);
        PlayerEvents.PlayerSnappedObjectGuidance.Invoke(snapObj.gameObject);
        return true;
    }

    public bool CanSnap(GrabbableObject candidate)
    {
        if (!SnapZoneActive) return false;
        if (candidate == null) return false;
        if (candidate.inSnapPosition) return false;
        if (!candidate.canSnap) return false;
        return snappableGrabbables != null && snappableGrabbables.Contains(candidate);
    }

    public void PreviewSnap(GrabbableObject candidate, GameObject renderSource)
    {
        if (!CanSnap(candidate)) return;

        if (snapCandidate != candidate)
        {
            ClearPreview();
            snapCandidate = candidate;
        }

        if (clone == null)
        {
            if (renderSource != null)
            {
                previewFromRenderOnly = true;
                clone = Instantiate(renderSource, snapPoint.position, snapPoint.rotation);
                ApplySnapMaterial(clone);
                StripPhysics(clone);
            }
        }
    }

    public bool SnapNow(GrabbableObject candidate)
    {
        if (!CanSnap(candidate)) return false;

        snapCandidate = candidate;
        previewFromRenderOnly = false;
        return TrySnap(candidate);
    }

    public void ClearPreview()
    {
        snapCandidate = null;
        if (clone != null)
        {
            Destroy(clone);
            clone = null;
        }
        previewFromRenderOnly = false;
    }
    
    
    void HandleClone()
    {
        if (snapCandidate == null) return;
        if (clone == null)
        {
            clone = Instantiate(snapCandidate.gameObject, snapPoint.position, snapPoint.rotation);
            clone.GetComponent<Collider>().enabled = false;
            clone.GetComponent<Rigidbody>().isKinematic = true;
            var childrenRenderers = clone.GetComponentsInChildren<Renderer>();
            var childrenColliders = clone.GetComponentsInChildren<Collider>();
            var cloneRend = clone.GetComponent<Renderer>();

            if (childrenRenderers.Length > 0)
            {
                foreach (Renderer r in childrenRenderers)
                {
                    r.material = SnapMaterial;
                }
            }

            if (childrenColliders.Length > 0)
            {
                foreach (Collider c in childrenColliders)
                {
                    c.enabled = false;
                }
            }
            
            if (cloneRend != null) cloneRend.material = SnapMaterial;
        }
    }

    private void ApplySnapMaterial(GameObject target)
    {
        if (target == null || SnapMaterial == null) return;
        var renderers = target.GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            r.material = SnapMaterial;
        }
    }

    private void StripPhysics(GameObject target)
    {
        if (target == null) return;
        var colliders = target.GetComponentsInChildren<Collider>(true);
        foreach (var c in colliders)
        {
            Destroy(c);
        }

        var rigidbodies = target.GetComponentsInChildren<Rigidbody>(true);
        foreach (var rb in rigidbodies)
        {
            Destroy(rb);
        }

        var joints = target.GetComponentsInChildren<Joint>(true);
        foreach (var j in joints)
        {
            Destroy(j);
        }
    }

    public void SetSnapZoneActive(bool active)
    {
        SnapZoneActive = active;
        // if (!active)
        // {
        //     snapCandidate = null;
        //     Destroy(clone);
        //     clone = null;
        //     snappedObject = null;
        // }
    }
}
