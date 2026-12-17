using System.Collections.Generic;
using UnityEngine;

public class TriggerEnterStep : SequenceStep
{
    [Header("Trigger/Collider References")]
    [SerializeField] private List<Collider> collidersToPutInTrigger;

    private HashSet<Collider> requiredColliders;
    private HashSet<Collider> collidersInTrigger;

    public override void InitializeStep()
    {
        Debug.Log("TriggerEnterStep initialized.");

        requiredColliders = new HashSet<Collider>(collidersToPutInTrigger);
        collidersInTrigger = new HashSet<Collider>();

        Collider triggerCollider = GetComponent<Collider>();
        if (triggerCollider == null || !triggerCollider.isTrigger)
        {
            Debug.LogWarning("TriggerEnterStep requires a trigger collider on the same GameObject.");
            return;
        }

#if UNITY_EDITOR
        Physics.SyncTransforms(); // Ensure accurate bounds in Edit Mode
#endif

        Collider[] overlaps = Physics.OverlapBox(
            triggerCollider.bounds.center,
            triggerCollider.bounds.extents,
            triggerCollider.transform.rotation,
            ~0,
            QueryTriggerInteraction.Collide
        );

        foreach (var overlap in overlaps)
        {
            if (requiredColliders.Contains(overlap))
            {
                collidersInTrigger.Add(overlap);
                Debug.Log($"Already in trigger: {overlap.name}");
            }
        }

        // The step is only marked initialized after InitializeStep returns, so completing here would be ignored and a
        // player already standing in the trigger would never get an enter event. Check on the first update instead.
        _checkOnUpdate = true;
    }

    private bool _checkOnUpdate;

    private void CheckCompletion()
    {
        if (collidersInTrigger.IsSupersetOf(requiredColliders))
        {
            Debug.Log("All required colliders are in the trigger.");
            CompleteStep();
        }
    }

    public override void StepUpdate()
    {
        if (!_checkOnUpdate || !Initialized) return;
        _checkOnUpdate = false;
        CheckCompletion();
    }
    public override void StepFixedUpdate() { }

    public override void Cleanup()
    {
        Debug.Log("TriggerEnterStep cleaned up.");
        collidersInTrigger?.Clear();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (collidersInTrigger == null || !requiredColliders.Contains(other)) return;

        if (collidersInTrigger.Add(other))
        {
            Debug.Log($"{other.name} entered -> {collidersInTrigger.Count}/{requiredColliders.Count}");
            CheckCompletion();
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (collidersInTrigger?.Contains(other) == true)
        {
            collidersInTrigger.Remove(other);
        }
    }
}
