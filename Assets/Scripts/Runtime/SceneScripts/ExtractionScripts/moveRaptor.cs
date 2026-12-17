using UnityEngine;

public class LookAndActivate : MonoBehaviour
{
    public Camera playerCamera;       // The player's camera
    public GameObject targetObject;  // The object to activate and make rotate
    public float activationTime = 5f; // Time the player needs to look at the object
    public float moveDistance = 5f;  // Distance the object moves forward
    public float moveSpeed = 2f;     // Speed at which the object moves forward

    private bool isLooking = false;
    private float lookTimer = 0f;
    private bool isActivated = false;
    private Vector3 targetPosition;

    void Update()
    {
        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        RaycastHit hit;

        // Check if the ray hits this object
        if (Physics.Raycast(ray, out hit) && hit.collider.gameObject == gameObject)
        {
            isLooking = true;
        }
        else
        {
            isLooking = false;
            lookTimer = 0f; // Reset the timer if not looking
        }

        if (isLooking)
        {
            lookTimer += Time.deltaTime;

            // If looked at for the required time, activate the target object
            if (lookTimer >= activationTime && !isActivated)
            {
                ActivateObject();
                isActivated = true;
            }
        }

        if (isActivated)
        {
            MoveAndRotateTargetObject();
        }
    }

    private void ActivateObject()
    {
        targetObject.SetActive(true);
        targetPosition = targetObject.transform.position + targetObject.transform.forward * moveDistance;
    }

    private void MoveAndRotateTargetObject()
    {
        // Move the object toward the target position
        targetObject.transform.position = Vector3.MoveTowards(
            targetObject.transform.position,
            targetPosition,
            moveSpeed * Time.deltaTime
        );

        // Rotate the object to look at the player
        Vector3 directionToPlayer = playerCamera.transform.position - targetObject.transform.position;
        Quaternion lookRotation = Quaternion.LookRotation(directionToPlayer);
        targetObject.transform.rotation = Quaternion.Slerp(
            targetObject.transform.rotation,
            lookRotation,
            Time.deltaTime * 2f // Adjust rotation speed if needed
        );
    }
}
