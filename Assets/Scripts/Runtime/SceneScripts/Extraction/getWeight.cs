using UnityEngine;
using TMPro;
using UnityEngine.InputSystem;

public class SnapAndUpdateText : MonoBehaviour
{
    public BoxCollider targetCollider;       // The object with the BoxCollider to snap to
    public TextMeshProUGUI textMeshPro;  // Reference to the TextMeshProUGUI component
    private GameObject inputObject;
    public Vector3 snapPositionOffset = Vector3.zero;
    public float snapSpeed = 5f; // Snap Speed
    private bool isSnapped = false; // Track if the bottle is snapped
    private Vector3 targetPosition; // Target position for smooth snapping
    private Quaternion targetRotation; // Target rotation for smooth snapping
    private bool canSnap = true; // Control if snapping is allowed
    private BoxCollider scaleCollider;
    public GameObject triggerObject;
    private Rigidbody rb; // Reference to the Rigidbody component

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

        rb = GetComponent<Rigidbody>();
    }
public bool hasSnapped = false; // Flag to ensure snapping only occurs once
public bool hasWeighed = false; // Flag to ensure weighing only occurs once
private void OnTriggerEnter(Collider other)
{
    if (canSnap && !hasSnapped && other.CompareTag("Scale"))
    {
        hasSnapped = true; // Set flag to true to prevent further snapping, triggers WeighBoat GameStep completion
        SnapToObject(other.GetComponent<BoxCollider>());
        hasWeighed = true;
        scaleCollider = other.GetComponent<BoxCollider>();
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
            
            // Check if the object is snapped onto the target object
            if (Vector3.Distance(transform.position, targetPosition) < 0.01f)
            {
                canSnap = false; // Disable further snapping
                UpdateText("5.517g");
                scaleCollider.enabled = false;
            }
            
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                Vector2 mousePos = Mouse.current.position.ReadValue();
                Ray ray = Camera.main.ScreenPointToRay(mousePos);
                RaycastHit hit;
                if (Physics.Raycast(ray, out hit))
                {
                    // Check if the clicked object is the trigger object (keypad or any other 3D object)
                    if (hit.collider != null && hit.collider.gameObject == triggerObject)
                    {
                        UpdateText("5.517g");

                        // Re-enable Rigidbody and unsnap the object
                        if (rb != null)
                        {
                            rb.isKinematic = false; // Re-enable the Rigidbody
                        }
                        isSnapped = false; // Bottle is now unsnapped
                        canSnap = false; // Disable further snapping

                        // Optionally call CompleteStep() when interaction with the trigger occurs
                        // FindObjectOfType<StepGuide>().CompleteStep();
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
            pickupScript.Drop(); // Call Drop() if PickupObject script is found
        }

        // Calculate the snap position within the BoxCollider
        Vector3 snapPosition = collider.bounds.center;

        // Set the target position and rotation
        targetPosition = snapPosition + collider.transform.TransformDirection(snapPositionOffset);
        targetRotation = Quaternion.Euler(270f, 0f, 0f); // Apply rotation of x 270, y 0, z 0

        // Set Rigidbody to kinematic to prevent physical interactions while snapping
        if (rb != null)
        {
            rb.isKinematic = true;
        }
        isSnapped = true; // Bottle is now snapped
    }

    // Optional: This method can be used to update the TextMeshPro text when needed
    public void UpdateText(string newText)
    {
        if (textMeshPro != null)
        {
            textMeshPro.text = newText;
        }
    }

}
