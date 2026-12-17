using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

// TODO: Remove this, use a regular animation w/animation events
public class DrawerSlide : MonoBehaviour
{
    public Transform drawer = null; // Reference to the drawer object

    [FormerlySerializedAs("ColumnGrabbableObject")] [Header("GrabbableObjectRef")] 
    public GrabbableObject SlideGrabbableObject;
    

    [Header("Optional")]
    public Transform childToMove = null; // Optional child object to move with the drawer
    public Vector3 childClosedLocalPosition; // Local position of the child when drawer is closed
    public Vector3 childOpenLocalPosition;   // Local position of the child when drawer is open

    private bool isOpen = false;
    private bool isAnimating = false; // To track if the animation is playing
    public float slideSpeed = .5f; // Units per second
    public Vector3 closedPosition; // Local position of the drawer when closed
    public Vector3 openPosition; // Local position of the drawer when open

    private Rigidbody drawerRb; // Reference to Rigidbody if present

    private void Awake()
    {
        if (drawer != null)
            drawerRb = drawer.GetComponent<Rigidbody>();
    }

    public void ToggleDrawer()
    {
        if (!isAnimating) // Only allow toggling if not currently animating
        {
            StartCoroutine(AnimateDrawer());
        }
    }

    private IEnumerator AnimateDrawer()
    {
        isAnimating = true;

        Vector3 targetPosition = isOpen ? closedPosition : openPosition;
        Vector3 childTargetPosition = isOpen ? childClosedLocalPosition : childOpenLocalPosition;

        // Activate the object at the beggining of open
        if (!isOpen && childToMove != null)
        {
            childToMove.gameObject.SetActive(true);
        }

        if (drawerRb == null)
        {
            // No Rigidbody: move by setting localPosition
            while (drawer.localPosition != targetPosition)
            {
                drawer.localPosition = Vector3.MoveTowards(drawer.localPosition, targetPosition, slideSpeed * Time.deltaTime);

                if (childToMove != null)
                {
                    childToMove.localPosition = Vector3.MoveTowards(childToMove.localPosition, childTargetPosition, slideSpeed * Time.deltaTime);
                }

                yield return null;
            }
        }
        else
        {
            // Rigidbody present: move using MovePosition
            while (drawer.localPosition != targetPosition)
            {
                Vector3 newPos = Vector3.MoveTowards(drawer.localPosition, targetPosition, slideSpeed * Time.deltaTime);
                drawerRb.MovePosition(drawer.parent.TransformPoint(newPos));

                if (childToMove != null)
                {
                    childToMove.localPosition = Vector3.MoveTowards(childToMove.localPosition, childTargetPosition, slideSpeed * Time.deltaTime);
                }

                yield return new WaitForFixedUpdate();
            }
        }

        isOpen = !isOpen;
        // Ensure final positions are set
        drawer.localPosition = targetPosition;
        if (childToMove != null){
            childToMove.localPosition = childTargetPosition;
            // Deactivate object after closed
            childToMove.gameObject.SetActive(isOpen);
        }


        isAnimating = false;
        if (SlideGrabbableObject != null)
        {
            Debug.Log("Reset respawn for drawer object");
            SlideGrabbableObject.SetCurrentPosAsRespawn();
        }
    }

    /// <summary>
    /// Opens or closes the drawer based on the shouldOpen parameter.
    /// </summary>
    public void SetDrawerOpen(bool shouldOpen)
    {
        if (!isAnimating && isOpen != shouldOpen)
        {
            StartCoroutine(AnimateDrawerToState(shouldOpen));
        }
    }

    private IEnumerator AnimateDrawerToState(bool open)
    {
        isAnimating = true;

        Vector3 targetPosition = open ? openPosition : closedPosition;
        Vector3 childTargetPosition = open ? childOpenLocalPosition : childClosedLocalPosition;

        if (drawerRb == null)
        {
            while (drawer.localPosition != targetPosition)
            {
                drawer.localPosition = Vector3.MoveTowards(drawer.localPosition, targetPosition, slideSpeed * Time.deltaTime);

                if (childToMove != null)
                {
                    childToMove.localPosition = Vector3.MoveTowards(childToMove.localPosition, childTargetPosition, slideSpeed * Time.deltaTime);
                }

                yield return null;
            }
        }
        else
        {
            while (drawer.localPosition != targetPosition)
            {
                Vector3 newPos = Vector3.MoveTowards(drawer.localPosition, targetPosition, slideSpeed * Time.deltaTime);
                drawerRb.MovePosition(drawer.parent.TransformPoint(newPos));

                if (childToMove != null)
                {
                    childToMove.localPosition = Vector3.MoveTowards(childToMove.localPosition, childTargetPosition, slideSpeed * Time.deltaTime);
                }

                yield return new WaitForFixedUpdate();
            }
        }

        // Ensure final positions are set
        drawer.localPosition = targetPosition;
        if (childToMove != null)
            childToMove.localPosition = childTargetPosition;

        isOpen = open;
        isAnimating = false;
        
        if (SlideGrabbableObject != null)
        {
            Debug.Log("Reset respawn for drawer object");
            SlideGrabbableObject.SetCurrentPosAsRespawn();
        }
    }

    public void SetChild(GameObject childGO)
    {
        if (childGO != null)
        {
            childToMove = childGO.transform;
            childClosedLocalPosition = childToMove.localPosition; // Store the local position when closed
            childOpenLocalPosition = childToMove.localPosition;   // Store the local position when open
        }
        else
        {
            Debug.LogWarning("Child GameObject is null. Cannot set child for DrawerSlide.");
        }
    }
}
