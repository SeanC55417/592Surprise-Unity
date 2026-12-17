using System.Collections.Generic;
using UnityEngine;

public class GrabbableOutlineManager : MonoBehaviour
{
    [SerializeField] private Camera targetCamera;
    [SerializeField] private float rayRange = 5f;
    [SerializeField] private LayerMask lookMask;
    [SerializeField] private Color canInteractColor = new Color(0f, 1f, 0f, 1f);
    [SerializeField] private Color cannotInteractColor = new Color(1f, 0.2f, 0.2f, 1f);
    [SerializeField] private bool disableDuringPlanarInteraction = true;
    [SerializeField] private string planarActionMapName = "Planar Interaction";

    private GrabbableOutline _currentOutline;
    private Color _currentColor;
    // Objects that snapped into place stay unlit until the player grabs or equips them again,
    // so finished placements don't need an OutlineSuppressionZone. Each maps to the step that was
    // running when it snapped.
    private readonly Dictionary<GrabbableObject, SequenceStep> _snapSuppressed = new Dictionary<GrabbableObject, SequenceStep>();

    private void Awake()
    {
        if (targetCamera == null)
            targetCamera = Camera.main;

        if (lookMask == 0)
            lookMask = LayerMask.GetMask("Default");
    }

    private void Update()
    {
        if (targetCamera == null) return;
        if (disableDuringPlanarInteraction && IsPlanarInteractionActive())
        {
            ClearCurrentOutline();
            return;
        }

        GrabbableOutline nextOutline = null;
        Color nextColor = canInteractColor;
        if (Physics.Raycast(targetCamera.transform.position, targetCamera.transform.forward, out RaycastHit hit,
                rayRange, lookMask, QueryTriggerInteraction.Ignore))
        {
            var grabbable = hit.collider.GetComponentInParent<GrabbableObject>();
            if (grabbable != null && !IsSnapSuppressed(grabbable) && !OutlineSuppressionZone.IsSuppressed(grabbable))
            {
                bool canInteract = grabbable.canGrab || grabbable.canEquip;
                nextColor = canInteract ? canInteractColor : cannotInteractColor;
                var outline = grabbable.GetComponent<GrabbableOutline>();
                if (outline != null && outline.enabled)
                {
                    nextOutline = outline;
                }
            }
        }

        if (_currentOutline != nextOutline)
        {
            if (_currentOutline != null) _currentOutline.SetOutlined(false);
            _currentOutline = nextOutline;
            if (_currentOutline != null)
            {
                _currentColor = nextColor;
                _currentOutline.SetOutlineColor(_currentColor);
                _currentOutline.SetOutlined(true);
            }
        }
        else if (_currentOutline != null && _currentColor != nextColor)
        {
            _currentColor = nextColor;
            _currentOutline.SetOutlineColor(_currentColor);
        }
    }

    private void OnEnable()
    {
        PlayerEvents.PlayerSnappedObject.AddListener(OnObjectSnapped);
        PlayerEvents.PlayerGrabbedObject.AddListener(OnObjectPickedUp);
        PlayerEvents.PlayerEquippedObject.AddListener(OnObjectPickedUp);
    }

    private void OnDisable()
    {
        PlayerEvents.PlayerSnappedObject.RemoveListener(OnObjectSnapped);
        PlayerEvents.PlayerGrabbedObject.RemoveListener(OnObjectPickedUp);
        PlayerEvents.PlayerEquippedObject.RemoveListener(OnObjectPickedUp);
        ClearCurrentOutline();
    }

    private void OnObjectSnapped(GameObject snappedObject, SnapZoneNew zone)
    {
        if (snappedObject == null || !snappedObject.TryGetComponent(out GrabbableObject grabbable)) return;
        _snapSuppressed[grabbable] = CurrentStep();
        if (_currentOutline != null && _currentOutline.gameObject == snappedObject)
            ClearCurrentOutline();
    }

    // A snapped object lights up again when a later step lists it as one of its objects.
    // The step that was running when it snapped doesn't count, since it usually asked for that snap.
    private bool IsSnapSuppressed(GrabbableObject grabbable)
    {
        if (!_snapSuppressed.TryGetValue(grabbable, out var snapStep)) return false;
        var step = CurrentStep();
        if (step == null || step == snapStep) return true;
        return step.SequenceGrabbableObjects == null || !step.SequenceGrabbableObjects.Contains(grabbable);
    }

    private static SequenceStep CurrentStep() =>
        SceneSequenceManager.Current != null ? SceneSequenceManager.Current.CurrentStep : null;

    private void OnObjectPickedUp(GameObject pickedUp)
    {
        if (pickedUp != null && pickedUp.TryGetComponent(out GrabbableObject grabbable))
            _snapSuppressed.Remove(grabbable);
    }

    private bool IsPlanarInteractionActive()
    {
        if (PlayerController.Instance == null || PlayerController.Instance.PlayerInput == null) return false;
        var map = PlayerController.Instance.PlayerInput.currentActionMap;
        if (map == null) return false;
        return string.Equals(map.name, planarActionMapName, System.StringComparison.Ordinal);
    }

    private void ClearCurrentOutline()
    {
        if (_currentOutline != null)
        {
            _currentOutline.SetOutlined(false);
            _currentOutline = null;
        }
    }
}
