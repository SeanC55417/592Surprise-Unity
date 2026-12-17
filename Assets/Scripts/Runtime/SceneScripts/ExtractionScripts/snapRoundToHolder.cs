using UnityEngine;

public class MultiSnap : MonoBehaviour
{
    public BoxCollider[] targetColliders; // Array of potential snap targets
    public Vector3 snapPositionOffset = Vector3.zero; // Optional position offset
    public float snapSpeed = 5f; // Snap Speed
    private Vector3 targetPosition; // Target position for smooth snapping
    private Quaternion targetRotation; // Target rotation for smooth snapping
    private bool isSnapped = false; // Track if the object is snapped
    private Rigidbody rb; // Reference to the Rigidbody component

    private void Start()
    {
        if (targetColliders == null || targetColliders.Length == 0)
        {
            Debug.LogError("No target colliders assigned.");
        }

        // rb = GetComponent<Rigidbody>();
        // if (rb != null)
        // {
        //     rb.isKinematic = true; // Disable Rigidbody initially
        // }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isSnapped)
        {
            foreach (BoxCollider target in targetColliders)
            {
                if (other == target)
                {
                    SnapToTarget(target);
                    break;
                }
            }
        }
    }

    private void Update()
    {
        if (isSnapped)
        {
            // Smoothly move towards the target position and rotation
            transform.position = Vector3.Lerp(transform.position, targetPosition, snapSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Lerp(transform.rotation, targetRotation, snapSpeed * Time.deltaTime);

            // Check if the object is close enough to be considered snapped
            if (Vector3.Distance(transform.position, targetPosition) < 0.01f)
            {
                isSnapped = false; // Disable further snapping logic
            }
        }
    }

    private void SnapToTarget(BoxCollider collider)
    {
        // Calculate the snap position within the BoxCollider
        Vector3 snapPosition = collider.bounds.center;

        // Set the target position and rotation
        targetPosition = snapPosition + collider.transform.TransformDirection(snapPositionOffset);
        targetRotation = Quaternion.Euler(0f, 0f, 0f); // Apply rotation of x 270, y 0, z 0

        // Set Rigidbody to kinematic to prevent physical interactions while snapping
        if (rb != null)
        {
            rb.isKinematic = true;
        }

        isSnapped = true; // Object is now snapping
    }
}
