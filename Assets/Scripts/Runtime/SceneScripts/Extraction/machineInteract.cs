using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LiquidVolumeFX {
    public class BottleSnapAndSpin : MonoBehaviour
    {
        public GameObject snapTargetObject;
        public float spinSpeed = 100f;
        public float snapSpeed = 5f;
        private bool isSnapped = false;
        public bool isSpinning = false;
        private GameObject inputObject;
        [SerializeField] private LiquidVolume liquidVolume;
        [SerializeField] private LiquidVolume receivingFlask;
        public float pourDuration = 15f;
        private float pourTimer = 0f;

        // Offsets for fine-tuning the snap position and rotation.
        public Vector3 snapPositionOffset = Vector3.zero;
        public Vector3 rotationOffset = Vector3.zero;

        private Vector3 targetPosition;
        private Quaternion targetRotation;

        public GameObject triggerObject;
        public bool hasSnapped = false;

        // Flag to prevent re-snapping.
        public bool canSnap = true;

        // Cached Rigidbody reference.
        private Rigidbody cachedRb;
        private Rigidbody rb;

        private void Start()
        {
            rb = GetComponent<Rigidbody>();
            if (rb == null)
            {
                Debug.LogError("No Rigidbody found on the object.");
            }
            if (snapTargetObject == null)
            {
                Debug.LogError("Snap Target Object is not assigned.");
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            // Only snap if allowed.
            if (canSnap && !hasSnapped && other.CompareTag("Nozzle"))
            {
                hasSnapped = true;
                SnapToTarget(snapTargetObject);
            }
        }

        private void Update()
        {
            if (isSnapped)
            {
                // Smoothly move toward the target position and rotation.
                transform.position = Vector3.Lerp(transform.position, targetPosition, snapSpeed * Time.deltaTime);
                transform.rotation = Quaternion.Lerp(transform.rotation, targetRotation, snapSpeed * Time.deltaTime);
            }

            // Listen for a click on the trigger object to start spinning/pouring.
            if (isSnapped && Mouse.current.leftButton.wasPressedThisFrame)
            {
                Vector2 mousePos = Mouse.current.position.ReadValue();
                Ray ray = Camera.main.ScreenPointToRay(mousePos);
                if (Physics.Raycast(ray, out RaycastHit hit) && hit.collider.gameObject == triggerObject)
                {
                    isSpinning = true;
                }
            }

            // Handle spinning and liquid pouring.
            if (isSnapped && isSpinning && pourTimer < pourDuration)
            {
                pourTimer += Time.deltaTime;
                transform.Rotate(Vector3.up * spinSpeed * Time.deltaTime);
                PourLiquid();
            }

            if (pourTimer >= pourDuration && isSpinning)
            {
                EndSpinAndKeepSnapped();
            }
        }

        private void SnapToTarget(GameObject target)
        {
            // Cache and destroy the current Rigidbody to prevent physics interference.
            cachedRb = GetComponent<Rigidbody>();
            if (cachedRb != null)
            {
                Destroy(cachedRb);
            }
            
            // Try to get the equipped object; if not found, default to this gameObject.
            PickupObject pickupScript = FindFirstObjectByType<PickupObject>();
            if (pickupScript != null)
            {
                inputObject = pickupScript.GetEquippedObject();
                pickupScript.Drop();
            }
            if (inputObject == null)
            {
                inputObject = this.gameObject;
            }
            
            // Set target position and rotation using the snap target's transform plus offsets.
            targetPosition = snapTargetObject.transform.position + snapPositionOffset;
            targetRotation = snapTargetObject.transform.rotation * Quaternion.Euler(rotationOffset);

            isSnapped = true;
            pourTimer = 0f;
        }
        
        private void EndSpinAndKeepSnapped()
        {
            if (inputObject == null)
            {
                Debug.LogError("inputObject is null in EndSpinAndKeepSnapped. Cannot add Rigidbody.");
                return;
            }

            isSnapped = false;
            isSpinning = false;
            pourTimer = 0f;

            // Re-add a Rigidbody to restore physics behavior, but set it to kinematic so it stays in place.
            rb = inputObject.GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = inputObject.AddComponent<Rigidbody>();
                Debug.Log("Rigidbody added in EndSpinAndKeepSnapped.");
            }
            rb.isKinematic = false;
            rb.useGravity = false;   // Disable gravity.

            canSnap = false;
            hasSnapped = false;
        }

        private void PourLiquid()
        {
            if (liquidVolume != null && receivingFlask != null)
            {
                float pourRate = 0.015f * Time.deltaTime;
                liquidVolume.level -= pourRate;
                receivingFlask.level += pourRate / 3;
            }
            else
            {
                Debug.LogError("LiquidVolume or Receiving Flask component not found");
            }
        }
    }
}
