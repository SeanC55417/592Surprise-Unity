using System.Collections;
using UnityEngine;

/// <summary>
/// Close-up (POI) fitting task for a PlanarInteractionStep (InteractorType Custom, EndPOIType NoEnd): the player
/// drags a part across the POI plane, turns it with Q/E, and lets go over its snap zone. The zone only takes the
/// part while it is turned the right way (within toleranceDegrees of the snap point), so turning it is part of
/// the task; the snap ghost appears only once it is lined up. When the part snaps, the step completes and the
/// close-up ends.
///
/// Wire Arm() to the step's StepStartEvent. That event runs before the step begins the POI session, so the POI
/// plane is moved here before PlanarObjectInteractor lines the parts up on it. One POI prefab can then serve
/// close-ups in different places in the same lab.
/// </summary>
[DefaultExecutionOrder(100)] // Apply the close-up lock after GlobalOptions enables general pickup.
public class PoiAlignedSnap : MonoBehaviour
{
    [SerializeField] private PlanarInteractionStep step;
    [SerializeField] private SnapZoneNew zone;
    [SerializeField] private GrabbableObject part;

    [Header("POI plane")]
    [Tooltip("The POI prefab root (PlanarObjectInteractor). Moved to the snap point first, since only parts near it take part.")]
    [SerializeField] private Transform poiRoot;
    [Tooltip("PlanarObjectInteractor's front and back planes. Moved to the snap point when the step starts, so the part " +
             "is dragged at the snap point's depth. The snap point is read then, so a zone that rides on a moving part works.")]
    [SerializeField] private Transform[] poiPlanes = new Transform[0];

    [Header("Alignment")]
    [Tooltip("Axis of the part, in its own space, that must point the same way as it does on the snap point.")]
    [SerializeField] private Vector3 partLocalUp = Vector3.up;
    [SerializeField] private float toleranceDegrees = 15f;
    [Tooltip("Wait after the snap before ending the close-up. PlanarObjectInteractor records the snapped pose 0.15 s " +
             "after the drop; ending the close-up sooner would put the part back where it started.")]
    [SerializeField] private float completeDelay = 0.35f;

    private bool _armed;
    private bool _done;

    /// <summary>True while the part is turned close enough to its snapped orientation.</summary>
    public bool IsAligned
    {
        get
        {
            if (part == null || zone == null || zone.snapPoint == null) return false;
            Vector3 now = part.transform.TransformDirection(partLocalUp);
            Vector3 wanted = zone.snapPoint.TransformDirection(partLocalUp);
            return Vector3.Angle(now, wanted) <= toleranceDegrees;
        }
    }

    private void Start()
    {
        if (!_armed && part != null) part.canGrab = part.canEquip = false;
    }

    public void Arm()
    {
        if (_armed || _done) return;
        _armed = true;

        Vector3 planePosition = zone != null && zone.snapPoint != null ? zone.snapPoint.position : transform.position;
        if (poiRoot != null) poiRoot.position = planePosition;
        foreach (Transform plane in poiPlanes)
            if (plane != null) plane.position = planePosition;

        // The part is kept out of reach until its close-up, since a part carried off its start spot would not be lined up
        // on the POI plane.
        if (part != null) part.canGrab = true;
        if (zone != null) zone.SnapZoneActive = false; // Update opens it while the part is lined up
        IgnoreWhatItFitsOn();
        PlayerEvents.PlayerSnappedObject.AddListener(OnSnapped);
    }

    /// <summary>
    /// The part has to overlap what it fits on (a cuff around the arm, a holder on the board), so it passes through the
    /// solid parts inside its snap zone instead of being stopped short of it.
    /// </summary>
    private void IgnoreWhatItFitsOn()
    {
        if (part == null || zone == null || !zone.TryGetComponent(out Collider zoneBox)) return;
        Collider[] mine = part.GetComponentsInChildren<Collider>();
        Bounds b = zoneBox.bounds;
        foreach (Collider other in Physics.OverlapBox(b.center, b.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
        {
            if (other.transform.IsChildOf(part.transform)) continue;
            if (other.bounds.size.magnitude > 2.5f) continue; // the bench or table under it still holds it up
            foreach (Collider c in mine)
                if (!c.isTrigger) Physics.IgnoreCollision(c, other, true);
        }
    }

    private void OnDisable()
    {
        PlayerEvents.PlayerSnappedObject.RemoveListener(OnSnapped);
    }

    private void Update()
    {
        if (!_armed || _done || zone == null) return;

        bool aligned = IsAligned;
        if (aligned == zone.SnapZoneActive) return;
        if (!aligned) zone.ClearPreview(); // drop the ghost and any candidate picked up while it was lined up
        zone.SnapZoneActive = aligned;
    }

    private void OnSnapped(GameObject snapped, SnapZoneNew snappedZone)
    {
        if (_done || snappedZone != zone || part == null || snapped != part.gameObject) return;
        _done = true;
        part.canGrab = false;
        part.canEquip = false;
        PlayerEvents.PlayerSnappedObject.RemoveListener(OnSnapped);
        StartCoroutine(Finish());
    }

    private IEnumerator Finish()
    {
        yield return new WaitForSecondsRealtime(completeDelay);
        zone.SnapZoneActive = false;
        if (step != null) step.CompleteStepAndEndPOI();
    }
}
