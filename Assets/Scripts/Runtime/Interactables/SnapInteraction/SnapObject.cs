using System.Collections;
using System.Linq;
using UnityEngine;

public class SnapObject : MonoBehaviour
{
    [Tooltip("List of compatible snap zones for this object")]
    public SnapZone[] snapZones;
    
    [Tooltip("Whether to show the snap visual with flashing effect")]
    public bool showVisualAsFlash = true;

    [Tooltip("When object Grab/Equip show all snap destinations")]
    public bool showAllAvailableSnaps = false;
    
    [HideInInspector] public SnapZone snapZoneLinked = null;
    
    private Rigidbody rb;
    private Coroutine snapCoroutine;
    private const float snapDuration = 0.3f;
    
    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        if (rb == null)
        {
            Debug.LogWarning($"SnapObject on {gameObject.name} has no Rigidbody component. Adding one.");
            rb = gameObject.AddComponent<Rigidbody>();
        }
    }
    
    /// <summary>
    /// Attempts to snap the object to the provided snap zone.
    /// </summary>
    public void TrySnap(SnapZone targetSnapZone)
    {
        if (targetSnapZone == null || !targetSnapZone.snapZoneActive || !snapZones.Contains(targetSnapZone)) return;

        Transform targetTransform = targetSnapZone.GetRenderCloneTransform();
        targetSnapZone.RemoveCloneRender();
        
        // Set up the relationship between this object and the snap zone
        snapZoneLinked = targetSnapZone;
        targetSnapZone.objectSetInSnapZone = this;

        // Scale object to snap zone
        transform.localScale = targetSnapZone.transform.localScale;
        
        // Stop any existing snapping coroutine before starting a new one
        if (snapCoroutine != null)
        {
            StopCoroutine(snapCoroutine);
        }
        
        // Start the snapping movement
        snapCoroutine = StartCoroutine(SnapToPosition(targetTransform.position, targetTransform.rotation, targetSnapZone.objectInteractableOnSnap));
    }
    
    /// <summary>
    /// Smoothly moves the object to the snap zone's position.
    /// </summary>
    private IEnumerator SnapToPosition(Vector3 targetPosition, Quaternion targetRotation, bool objectInteractableOnSnap)
    {
        // Temporarily disable colliders for smooth movement
        SetCollidersEnabled(false);
        
        float elapsedTime = 0f;
        transform.GetPositionAndRotation(out Vector3 startPos, out Quaternion startRot);
        
        while (elapsedTime < snapDuration)
        {
            elapsedTime += Time.deltaTime;
            float t = elapsedTime / snapDuration;
            
            // Use smooth interpolation
            float smoothT = Mathf.SmoothStep(0, 1, t);
            transform.SetPositionAndRotation(
                Vector3.Lerp(startPos, targetPosition, smoothT), 
                Quaternion.Slerp(startRot, targetRotation, smoothT)
            );
            
            yield return null;
        }
        
        // Ensure final position and rotation are set precisely
        transform.SetPositionAndRotation(targetPosition, targetRotation);
        
        // Stop any residual physics motion

        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;

            transform.SetParent(snapZoneLinked.transform);

            if (objectInteractableOnSnap == false)
            {
                rb.isKinematic = true;
                // SetObjectInteractable(objectInteractableOnSnap);
            }
            else
            {
                SetCollidersEnabled(true);
            }
        }
        
        Debug.Log($"Object {gameObject.name} snapped to {snapZoneLinked.gameObject.name}.");
        
        // Notify any listeners that the object was snapped
        //PlayerEvents.PlayerSnappedObject?.Invoke(this, snapZoneLinked);
    }
    
    /// <summary>
    /// Checks all compatible snap zones and renders visual preview if in range.
    /// </summary>
    public void CheckAndRenderIfInSnapZone()
    {
        foreach (SnapZone snapZone in snapZones)
        {
            if (snapZone == null) continue;
            
            if (snapZone.IsSnapObjectInSnapZone(gameObject) && snapZone.objectSetInSnapZone == null)
            {
                snapZone.ShowSnapVisual(gameObject);
            }
        }
    }
    
    /// <summary>
    /// Returns the closest available snap zone that this object can snap to.
    /// </summary>
    public SnapZone GetClosestAvailableSnapZone()
    {
        SnapZone closestSnapZone = null;
        float closestDistance = Mathf.Infinity;
       
        foreach (SnapZone snapZone in snapZones)
        {
            if (snapZone == null) continue;
            
            // Skip if not in zone or zone is already occupied
            if (!snapZone.IsSnapObjectInSnapZone(gameObject) || snapZone.objectSetInSnapZone != null)
                continue;
                
            float distance = Vector3.Distance(snapZone.transform.position, transform.position);
            if (distance < closestDistance)
            {
                closestDistance = distance;
                closestSnapZone = snapZone;
            }
        }
        
        return closestSnapZone;
    }

    public void SetShowAllAvailableZones(bool active)
    {
        showAllAvailableSnaps = active;
    }

    // public void SetObjectInteractable(bool interactable)
    // {
    //     rb.useGravity = interactable;
    //     if (TryGetComponent(out GrabbableObject g))
    //     {
    //         g.setKinematicBeforeGrab(true);
    //     }
    //     else {
    //         Debug.Log("could not find grabObject component");
    //     }
    //     SetCollidersEnabled(interactable);
    // }

    /// <summary>
    /// Enables or disables all colliders on this object and its children.
    /// </summary>
    public void SetCollidersEnabled(bool enabled)
    {
        foreach (Collider collider in GetComponentsInChildren<Collider>())
        {
            collider.enabled = enabled;
        }
    }
    
    /// <summary>
    /// Unsnaps the object from its current snap zone.
    /// </summary>
    public void Unsnap()
    {
        if (snapZoneLinked != null)
        {
            snapZoneLinked.objectSetInSnapZone = null;
            snapZoneLinked = null;
        }
    }

    public void SetInteractiveFromSnap()
    {
        if (rb == null)
        {
            Debug.LogError("RigidBody on SnapObject null");
            return;
        }

        rb.isKinematic = false;
        SetCollidersEnabled(true);
    }
}