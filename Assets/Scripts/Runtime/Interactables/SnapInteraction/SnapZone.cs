using System.Linq;
using Unity.Mathematics;
using UnityEngine;

public class SnapZone : MonoBehaviour
{

    /* Note for later:
        Create struct for snap object
            1. Explicitly state scale to specific snap zone
            2. Explicitly state collider toggle on snap
            3. Maybe add events on snap
    */

    [Tooltip("Whether this snap zone can accept objects")]
    public bool snapZoneActive = true;
    [Tooltip("Whether the collider of snap object is re-enabled on snap")]
    public bool objectInteractableOnSnap = true;
    
    [HideInInspector] public SnapObject objectSetInSnapZone = null;
    
    private GameObject renderClone = null;
    private Collider snapZoneCollider;
    private static Material renderMaterial;

    private void Start()
    {
        InitializeComponents();
    }

    private void OnValidate()
    {
        snapZoneCollider = GetComponent<Collider>();
        if (snapZoneCollider != null)
        {
            snapZoneCollider.isTrigger = true;
        }
    }

    private void InitializeComponents()
    {
        // Load material only once
        if (renderMaterial == null)
        {
            renderMaterial = Resources.Load<Material>("SnapVisual");
            if (renderMaterial == null)
            {
                Debug.LogError("SnapVisual material not found in Resources folder!");
            }
        }

        // Get required components
        snapZoneCollider = GetComponent<Collider>();
        if (snapZoneCollider == null)
        {
            Debug.LogError($"SnapZone on {gameObject.name} is missing a collider!");
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!snapZoneActive || objectSetInSnapZone != null) return;
        
        if (other.TryGetComponent(out SnapObject snapObject))
        {
            ShowSnapVisual(snapObject.gameObject);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        RemoveCloneRender();
    }

    public Transform GetRenderCloneTransform()
    {
        return renderClone != null ? renderClone.transform : transform;
    }

    public void RemoveCloneRender()
    {
        if (renderClone != null)
        {
            Destroy(renderClone);
            renderClone = null;
        }
    }

    /// <summary>
    /// Creates a visual-only clone of the target object, positioned and scaled correctly within the snap zone.
    /// </summary>
    public void ShowSnapVisual(GameObject targetObject)
    {
        if (!snapZoneActive || targetObject == null || !targetObject.TryGetComponent(out SnapObject snapObject) || !snapObject.snapZones.Contains(this)) return;

        // Remove existing render clone before creating a new one
        RemoveCloneRender();
        
        // Adjust material property block for flash effect
        MaterialPropertyBlock propertyBlock = new MaterialPropertyBlock();
        propertyBlock.SetFloat("_Flash", snapObject.showVisualAsFlash ? 1.0f : 0.0f);
                
        // Create a new empty GameObject to hold the renderers
        renderClone = new GameObject($"{targetObject.name}_RenderClone");
        renderClone.transform.SetParent(transform);
        renderClone.transform.localPosition = Vector3.zero;
        
        // Set the local scale to match what will happen during actual snapping
        renderClone.transform.localScale = Vector3.one;

        // Create all renderer clones
        CreateRendererClones(targetObject, propertyBlock);

        // Position clone correctly
        PositionCloneAtCorrectHeight();
    }

    private void CreateRendererClones(GameObject targetObject, MaterialPropertyBlock propertyBlock)
    {
        // Get all renderers from the target object
        Renderer[] originalRenderers = targetObject.GetComponentsInChildren<Renderer>();
        if (originalRenderers.Length == 0) return;
        
        // Create renderer clones
        foreach (Renderer originalRenderer in originalRenderers)
        {
            GameObject renderChild = new GameObject($"{originalRenderer.gameObject.name}_Render");
            renderChild.transform.SetParent(renderClone.transform, false);
            renderChild.transform.SetLocalPositionAndRotation(
                originalRenderer.transform.localPosition, 
                originalRenderer.transform.localRotation
            );
            renderChild.transform.localScale = originalRenderer.transform.localScale;
            
            // Copy mesh if available
            if (originalRenderer.TryGetComponent(out MeshFilter originalMeshFilter))
            {
                MeshFilter newMeshFilter = renderChild.AddComponent<MeshFilter>();
                newMeshFilter.sharedMesh = originalMeshFilter.sharedMesh;
            }
            
            // Apply visual material
            MeshRenderer newMeshRenderer = renderChild.AddComponent<MeshRenderer>();
            newMeshRenderer.sharedMaterials = renderMaterial ? 
                new Material[] { renderMaterial } : originalRenderer.sharedMaterials;
            newMeshRenderer.SetPropertyBlock(propertyBlock);
        }
    }

    private void PositionCloneAtCorrectHeight()
    {
        // Calculate combined bounds of the clone
        Bounds combinedBounds = new Bounds();
        bool boundsInitialized = false;
        
        Renderer[] cloneRenderers = renderClone.GetComponentsInChildren<Renderer>();
        foreach (Renderer renderer in cloneRenderers)
        {
            if (!boundsInitialized)
            {
                combinedBounds = renderer.bounds;
                boundsInitialized = true;
            }
            else
            {
                combinedBounds.Encapsulate(renderer.bounds);
            }
        }
        
        if (!boundsInitialized) return; // No renderers found
        
        // Calculate height adjustment to place the bottom of the object at the snap zone position
        float lowestPointY = combinedBounds.min.y;
        float clonePositionY = renderClone.transform.position.y;
        float heightOffset = clonePositionY - lowestPointY;
        float targetY = transform.position.y + heightOffset;
        
        // Apply the adjusted position and rotation
        renderClone.transform.SetPositionAndRotation(
            new Vector3(
                renderClone.transform.position.x, 
                targetY, 
                renderClone.transform.position.z
            ),
            transform.rotation
        );
    }

    public bool IsSnapObjectInSnapZone(GameObject obj)
    {
        return obj != null && 
               obj.TryGetComponent(out Collider objCollider) && 
               snapZoneCollider.bounds.Intersects(objCollider.bounds);
    }

    public void SetSnapZoneActive(bool active) => snapZoneActive = active;
}