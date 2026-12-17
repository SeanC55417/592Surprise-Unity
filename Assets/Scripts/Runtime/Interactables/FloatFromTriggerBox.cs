using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

[RequireComponent(typeof(BoxCollider))]
public class FloatFromTriggerBox : MonoBehaviour
{
    [SerializeField] private GameObject floatArea;
    [SerializeField] private ProgressWheel progressWheel;
    [SerializeField] private UnityEvent Event;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip during;
    [SerializeField] private AudioClip ding;
    [SerializeField] private bool runOnTrigger = true;
    [SerializeField] private Axis floatAxis = Axis.X; // New: choose axis in inspector

    private BoxCollider boxCollider;
    private HashSet<GameObject> objectsInTrigger;

    public enum Axis { X, Z }

    public bool complete;


    void Start()
    {
        boxCollider = GetComponent<BoxCollider>();
        if (boxCollider == null)
            Debug.LogError($"BoxCollider not found on {gameObject.name}");

        if (floatArea == null)
            Debug.LogError($"Float area not assigned on {gameObject.name}");

        if (progressWheel == null)
            Debug.LogError($"Progress wheel not set on {gameObject.name}");
        else
        {
            
        }
            //progressWheel.onProgressComplete.AddListener(FloatObjectsInsideCollider);

        objectsInTrigger = new();
    }

    void OnTriggerEnter(Collider other)
    {
        if (complete) return;
        objectsInTrigger.Add(other.gameObject);

        if (runOnTrigger && !progressWheel.isRunning)
        {
            progressWheel.RunProgressWheel();
            audioSource.PlayOneShot(during);
        }
    }

    public void RunFloatSequence()
    {
        if (complete) return;
        if (!progressWheel.isRunning && objectsInTrigger.Count > 0)
        {
            complete = true;
            progressWheel.RunProgressWheel();
            audioSource.PlayOneShot(during);
        }
    }

    private void FloatObjectsInsideCollider()
    {
        Collider areaCollider = floatArea.GetComponent<Collider>();
        if (areaCollider == null)
        {
            Debug.LogError("Float area does not have a collider.");
            return;
        }

        Bounds bounds = areaCollider.bounds;
        float margin;
        float current;
        Vector3 area = floatArea.transform.position;

        if (floatAxis == Axis.X)
        {
            margin = Mathf.Abs((bounds.max.x - bounds.min.x) / (objectsInTrigger.Count + 1));
            current = bounds.min.x;
        }
        else // Axis.Z
        {
            margin = Mathf.Abs((bounds.max.z - bounds.min.z) / (objectsInTrigger.Count + 1));
            current = bounds.min.z;
        }

        foreach (var item in objectsInTrigger)
        {
            current += margin;
            Vector3 newPos;
            if (floatAxis == Axis.X)
                newPos = new Vector3(current, area.y, area.z);
            else
                newPos = new Vector3(area.x, area.y, current);

            item.transform.position = newPos;

            if (item.TryGetComponent(out Rigidbody rb))
            {
                rb.useGravity = false;
                rb.angularVelocity = new Vector3(
                    Random.Range(0.25f, 1f),
                    Random.Range(0.25f, 1f),
                    Random.Range(0.25f, 1f)
                );
            }
        }

        Event?.Invoke();
        audioSource.PlayOneShot(ding);
        objectsInTrigger.Clear();
    }

    public void SetRunOnTrigger(bool value)
    {
        runOnTrigger = value;
    }
}
