using UnityEngine;

public class VialToFreezer : MonoBehaviour
{
    public GameObject snapTargetObject;
    public GameObject triggerObject;
    public Vector3 snapPositionOffset = Vector3.zero; 
    public float snapSpeed = 5f;                
    private GameObject inputObject;
    private Vector3 targetPosition;
    private Quaternion targetRotation;
    public bool isSnapped = false;
    private bool hasSnapped = false;        
    private bool canSnap = true;

    private Rigidbody rb;                
    private Rigidbody cachedRb;

    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        if (snapTargetObject == null)
        {
            Debug.LogError($"No snap target assigned. {gameObject.name}");
        }
        if (triggerObject == null)
        {
            Debug.LogError("No snap trigger collider assigned.");
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        // Check if the object enters the separate snap trigger.
        if (canSnap && !hasSnapped && other.gameObject == triggerObject)
        {
            hasSnapped = true;
            SnapToTarget(snapTargetObject);
        }
    }

    private void Update()
    {
        if (isSnapped)
        {
            // Smoothly move towards the target position and rotation.
            transform.position = Vector3.Lerp(transform.position, targetPosition, snapSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Lerp(transform.rotation, targetRotation, snapSpeed * Time.deltaTime);

            // Once close enough, finalize the snapping.
            if (Vector3.Distance(transform.position, targetPosition) < 0.01f)
            {
                transform.position = targetPosition;
                transform.rotation = targetRotation;
                isSnapped = false;

                // Set Rigidbody to kinematic so it remains fixed in place.
                if (rb != null)
                {
                    rb.isKinematic = true;
                }
            }
        }
    }

    private void SnapToTarget(GameObject target)
    {
        // I was having problem with snapping and foudn that just removing the rigidboy and adding it back fixed the problem I was having
            cachedRb = GetComponent<Rigidbody>();
            if (cachedRb != null)
            {
                Destroy(cachedRb);
            }

            PickupObject pickupScript = FindFirstObjectByType<PickupObject>();
            if (pickupScript != null)
            {
                inputObject = pickupScript.GetEquippedObject();
                pickupScript.Drop();
            }

            // Use the target empty GameObject's transform for snapping
            targetPosition = target.transform.position + snapPositionOffset;
            targetRotation = target.transform.rotation;

            isSnapped = true;
    }
}
