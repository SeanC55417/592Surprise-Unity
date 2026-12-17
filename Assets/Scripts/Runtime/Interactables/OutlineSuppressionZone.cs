using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Grabbables resting inside this zone don't get a hover outline (e.g. items already set down in the
/// cell culture hood). Put it on a GameObject with a trigger collider that covers the area.
/// Supports Box, Sphere, Capsule and convex Mesh colliders.
/// </summary>
[RequireComponent(typeof(Collider))]
public class OutlineSuppressionZone : MonoBehaviour
{
    private static readonly List<OutlineSuppressionZone> ActiveZones = new List<OutlineSuppressionZone>();

    private Collider _area;

    private void Awake()
    {
        _area = GetComponent<Collider>();
    }

    private void OnEnable() => ActiveZones.Add(this);
    private void OnDisable() => ActiveZones.Remove(this);

    public bool Contains(Vector3 worldPoint)
    {
        if (_area == null || !_area.enabled) return false;
        return (_area.ClosestPoint(worldPoint) - worldPoint).sqrMagnitude < 1e-6f;
    }

    /// <summary>True when the grabbable's center sits inside any active zone.</summary>
    public static bool IsSuppressed(GrabbableObject grabbable)
    {
        if (ActiveZones.Count == 0 || grabbable == null) return false;

        Vector3 point = grabbable.TryGetComponent(out Rigidbody rb) ? rb.worldCenterOfMass : grabbable.transform.position;
        foreach (var zone in ActiveZones)
            if (zone.Contains(point)) return true;
        return false;
    }
}
