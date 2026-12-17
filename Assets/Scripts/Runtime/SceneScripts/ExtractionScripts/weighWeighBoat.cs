using UnityEngine;
using TMPro;
using UnityEngine.InputSystem;

public class weighWeighBoat : MonoBehaviour
{
    
    public BoxCollider targetCollider;
    public TextMeshProUGUI textMeshPro;  
    private GameObject inputObject;
    public Vector3 snapPositionOffset = Vector3.zero;
    public float snapSpeed = 5f; 
    private bool isSnapped = false; 
    private Vector3 targetPosition; 
    private Quaternion targetRotation; 
    private bool canSnap = true;

    public GameObject triggerObject;
    public bool isTared = false; 
    private Rigidbody rb;

    private void Start()
    {
        if (targetCollider == null)
        {
            Debug.LogError("Target Object is not assigned.");
        }
        if (textMeshPro == null)
        {
            Debug.LogError("TextMeshPro component is not assigned.");
        }
    }
public bool hasSnapped = false; // Flag to ensure snapping only occurs once

private void OnTriggerEnter(Collider other)
{
    if (canSnap && !hasSnapped && other.CompareTag("Scale"))
    {
        // Set flag to true to prevent further snapping, triggers WeighBoat GameStep completion
        hasSnapped = true;
        UpdateText("2.322g");
        SnapToObject(other.GetComponent<BoxCollider>());
        // FindObjectOfType<StepGuide>().CompleteStep();
        // Destroy (rb);
    }
}


    private void Update()
    {
        // Handle snapping logic
        if (isSnapped)
        {
            // Smoothly move towards the target position and rotation
            transform.position = Vector3.Lerp(transform.position, targetPosition, snapSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Lerp(transform.rotation, targetRotation, snapSpeed * Time.deltaTime);

            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                Vector2 mousePos = Mouse.current.position.ReadValue();
                Ray ray = Camera.main.ScreenPointToRay(mousePos);
                RaycastHit hit;
                if (Physics.Raycast(ray, out hit))
                {
                    if (hit.collider != null && hit.collider.gameObject == triggerObject)
                    {
                        UpdateText("0.000g");
                        isSnapped = false;
                        canSnap = false; 
                        isTared = true;
                    }
                }
            }
        }
    }
    
    private void SnapToObject(BoxCollider collider)
    {
        PickupObject pickupScript = FindFirstObjectByType<PickupObject>();
        if (pickupScript != null)
        {   
            inputObject = pickupScript.GetEquippedObject();
            pickupScript.Drop();

        }

        // Calculate the snap position within the BoxCollider
        Vector3 snapPosition = collider.bounds.center;

        // Set the target position and rotation
        targetPosition = snapPosition + collider.transform.TransformDirection(snapPositionOffset);
        targetRotation = Quaternion.Euler(270f, 0f, 0f);

        if (rb != null)
        {
            rb.isKinematic = true;
        }
        // Set the flag to true to indicate that the object is snapped moves to next step
        isSnapped = true; 
    }

    public void UpdateText(string newText)
    {
        if (textMeshPro != null)
        {
            textMeshPro.text = newText;
        }
    }
    
    public bool IsSnapped()
    {
        return isSnapped;
    }
}
