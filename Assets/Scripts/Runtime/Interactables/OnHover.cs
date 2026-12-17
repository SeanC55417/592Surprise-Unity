using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

public class HoverHandler : MonoBehaviour
{
    public UnityEvent onHoverEnter; // Event when object is hovered
    public UnityEvent onHoverExit;  // Event when hover exits

    private bool isHovered = false; // Track hover state

    private Camera mainCamera;

    private void Start()
    {
        mainCamera = Camera.main;
    }

    private void Update()
    {
        if (mainCamera == null) return;

        // Get mouse position using the new Input System
        Vector2 mousePosition = Mouse.current.position.ReadValue();
        Ray ray = mainCamera.ScreenPointToRay(mousePosition);
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit, Mathf.Infinity, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
        {
            if (hit.collider != null && hit.collider.gameObject == gameObject)
            {
                if (!isHovered)
                {
                    OnHoverEnter();
                }
            }
            else
            {
                if (isHovered)
                {
                    OnHoverExit();
                }
            }
        }
        else
        {
            if (isHovered)
            {
                OnHoverExit();
            }
        }
    }

    private void OnHoverEnter()
    {
        isHovered = true;
        onHoverEnter.Invoke(); // Invoke the hover enter event
    }

    private void OnHoverExit()
    {
        isHovered = false;
        onHoverExit.Invoke(); // Invoke the hover exit event
    }
}
