using UnityEngine;

public class FixUpright : MonoBehaviour
{
    private Quaternion initialRotation; // Store the initial rotation of the object
    private PickupObject pickupScript;  // Reference to the PickupObject script

    void Start()
    {
        // Store the initial rotation when the script starts
        initialRotation = transform.rotation;

        // Find the PickupObject script on the player (or adjust as needed)
        pickupScript = FindFirstObjectByType<PickupObject>();
    }

    void Update()
    {
        // If this object is no longer held, reset its rotation
        if (pickupScript != null && pickupScript.GetEquippedObject() == gameObject)
        {
            // Object is currently held; do nothing
            return;
        }

        // If the object is not held, reset its rotation
        ResetRotation();
    }

    void ResetRotation()
    {
        // Reset the object's rotation to its initial value
        transform.rotation = initialRotation;
    }
}
