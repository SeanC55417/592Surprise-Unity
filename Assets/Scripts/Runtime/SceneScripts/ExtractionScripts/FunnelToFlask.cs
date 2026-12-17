using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LiquidVolumeFX {
    public class FunneltoFlask : MonoBehaviour {
        public BoxCollider targetCollider; // BoxCollider Ref
        public float snapSpeed = 5f; // Snap Speed
        private bool isSnapped = false; // Track if the bottle is snapped
        private bool isSpinning = false; // Track if spinning has started
        private GameObject inputObject;
        [SerializeField] private LiquidVolume liquidVolume;
        public float pourDuration = 15f; // Duration of the pouring and spinning in seconds
        private float pourTimer = 0f; // Timer to track pouring time
        public Vector3 snapPositionOffset = Vector3.zero;
        private Vector3 targetPosition; // Target position for smooth snapping
        private Quaternion targetRotation; // Target rotation for smooth snapping
        public GameObject triggerObject;
        private bool canSnap = true; // Control if snapping is allowed

        private bool hasSnapped = false; // Flag to ensure snapping only occurs once
        private bool triggerActivated = false; // Flag to track if the trigger has been activated
        private Rigidbody rb; // Reference to the Rigidbody component

        private void Start() {
            if (targetCollider == null) {
                Debug.LogError("Target Object is not assigned.");
            }

            rb = GetComponent<Rigidbody>();
            if (rb == null) {
                Debug.LogError("Rigidbody component is missing on the object.");
            }
        }

        private void OnTriggerEnter(Collider other) {
            if (canSnap && !hasSnapped && other.CompareTag("Sink")) {
                hasSnapped = true; // Set flag to true to prevent further snapping
                SnapToObject(other.GetComponent<BoxCollider>());
            }
        }

        private void Update() {
            // Handle snapping logic
            if (isSnapped) {
                // Smoothly move towards the target position and rotation
                transform.position = Vector3.Lerp(transform.position, targetPosition, snapSpeed * Time.deltaTime);
                transform.rotation = Quaternion.Lerp(transform.rotation, targetRotation, snapSpeed * Time.deltaTime);

                // Check for unsnap after timer expires
                if (pourTimer >= pourDuration) {
                    Unsnap();
                }
            }

            // Check for user click on the trigger object to start spinning and pouring
            if (isSnapped && !triggerActivated && Input.GetMouseButtonDown(0)) { // Detects left-click
                Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
                RaycastHit hit;
                if (Physics.Raycast(ray, out hit)) {
                    // Check if the clicked object is the trigger object (keypad or any other 3D object)
                    if (hit.collider != null && hit.collider.gameObject == triggerObject) {
                        isSpinning = true; // Start spinning and pouring when trigger object is clicked
                        triggerActivated = true; // Mark trigger as activated
                    }
                }
            }

            // Handle spinning and pouring logic
            if (isSnapped && isSpinning && pourTimer < pourDuration) {
                pourTimer += Time.deltaTime;
                PourLiquid();
            }
        }

        private void SnapToObject(BoxCollider collider) {
            // Calculate the snap position within the BoxCollider
            Vector3 snapPosition = collider.bounds.center;

            // Set the target position and rotation
            targetPosition = snapPosition + collider.transform.TransformDirection(snapPositionOffset) + new Vector3(0, 0.5f, 0); // Adjusting Y position for upward snap

            if (rb != null) {
                rb.isKinematic = true;
            }

            isSnapped = true; // Bottle is now snapped
            pourTimer = 0f; // Reset the timer when snapped
        }

        void PourLiquid() {
            if (liquidVolume != null) {
                float pourRate = 0.4f * Time.deltaTime;

                // Drain the current flask
                liquidVolume.level += pourRate;
            } else {
                Debug.LogError("LiquidVolume component not found");
            }
        }

        void Unsnap() {
            if (rb != null) {
                rb.isKinematic = false; // Re-enable the Rigidbody
            }
            isSnapped = false; // Mark as unsnapped
            canSnap = false; // Disable further snapping
            transform.position -= new Vector3(0, -0.1f, 0); // Move downwards to unsnap
            pourTimer = 0f; // Reset the pour timer for future snaps
            // Uncomment the next line if needed for step tracking:
            // FindObjectOfType<StepGuide>().CompleteStep();
        }
    }
}
