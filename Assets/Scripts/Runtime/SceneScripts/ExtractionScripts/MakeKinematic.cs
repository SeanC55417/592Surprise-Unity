using UnityEngine;

public class ColliderTrigger : MonoBehaviour
{
    // This function is called when another collider enters the trigger collider attached to this object
    private void OnTriggerEnter(Collider other)
    {
        // Check if the other object has a Rigidbody component
        Rigidbody rb = other.GetComponent<Rigidbody>();
        
        if (rb != null)
        {
            // Set the isKinematic property of the Rigidbody to false
            rb.isKinematic = false;
        }
    }
}
