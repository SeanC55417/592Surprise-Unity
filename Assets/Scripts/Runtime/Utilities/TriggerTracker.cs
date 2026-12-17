using UnityEngine;
using UnityEngine.Events;
using System.Collections.Generic;
using System;

/// <summary>
/// Tracks GameObjects that enter and exit a trigger zone.
/// Invariant: All objects in the tracker must have Rigidbodies
/// </summary>
public class TriggerTracker : MonoBehaviour
{
    public event UnityAction<GameObject> OnObjectEntered;
    public event UnityAction<GameObject> OnObjectExited;

    private readonly HashSet<GameObject> objectsInTrigger = new();
    [NonSerialized] public bool active = true;  // Active by default

    private void OnTriggerEnter(Collider other)
    {
        if (!active || !other.TryGetComponent<Rigidbody>(out _)) return;
        if (objectsInTrigger.Add(other.gameObject))
        {
            OnObjectEntered?.Invoke(other.gameObject);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (objectsInTrigger.Remove(other.gameObject))
        {
            OnObjectExited?.Invoke(other.gameObject);
        }
    }


    /// <summary>
    /// Checks if a given object is currently inside the trigger zone.
    /// </summary>
    /// <param name="obj">The GameObject to check.</param>
    /// <returns>True if the object is inside, otherwise false.</returns>
    public bool IsObjectInside(GameObject obj) => objectsInTrigger.Contains(obj);

    /// <summary>
    /// Retrieves a read-only collection of objects inside the trigger zone.
    /// </summary>
    /// <returns>A read-only collection of GameObjects.</returns>
    public IReadOnlyCollection<GameObject> GetObjectsInside() => objectsInTrigger;

    private void OnDestroy()
    {
        OnObjectEntered = null;
        OnObjectExited = null;
        objectsInTrigger.Clear();
    }
}