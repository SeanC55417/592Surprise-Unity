using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class CapHandler : MonoBehaviour, IClickable
{
    [SerializeField] private GameObject cap;
    [SerializeField] private bool canToggleCap;
    [SerializeField] private bool capOn;
    [SerializeField] private GameObject capParent;
    [SerializeField] private float removeForce = 1.0f;
    [SerializeField] private Vector3 additionalForceDir;
    [SerializeField] private float additionalForceScale;
    [Header("Uncapped Placement")]
    [SerializeField] private bool placeCapAtUncappedTarget;
    [SerializeField] private Transform uncappedTarget;
    [SerializeField] private bool parentToUncappedTarget = true;
    [Tooltip("With no uncapped target, set the cap down beside the container (toward the camera) instead of popping it off with physics.")]
    [SerializeField] private bool setAsideWhenNoTarget = true;
    [SerializeField] private UnityEvent Uncapped;
    [SerializeField] private UnityEvent Capped;

    private Vector3 _cachedCapPos;
    private Vector3 _cachedCapRot;
    private Vector3 _cachedLocalScale;
    private Collider _collider;
    private MeshRenderer _capMeshRenderer;

    private LayerMask _includePipetteLayerMask;

    private static readonly List<CapHandler> Handlers = new();

    public bool IsCapped => capOn;

    /// <summary>The handler whose cap or container was clicked, so the cap itself is a click target too.</summary>
    public static CapHandler FindFor(GameObject clicked)
    {
        if (clicked == null) return null;
        foreach (var handler in Handlers)
        {
            if (handler.cap != null && (clicked == handler.cap || clicked.transform.IsChildOf(handler.cap.transform)))
                return handler;
        }
        return clicked.GetComponentInParent<CapHandler>();
    }
    
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        _cachedCapPos = cap.transform.localPosition;
        _cachedCapRot = cap.transform.localRotation.eulerAngles;
        _cachedLocalScale = cap.transform.localScale;

        _collider = cap.GetComponent<Collider>();
        _collider.enabled = true;
        _capMeshRenderer = cap.GetComponent<MeshRenderer>();
        //_includePipetteLayerMask = LayerMask.NameToLayer("Pipettes");

    }

    private void OnEnable()
    {
        if (!Handlers.Contains(this)) Handlers.Add(this);
        if (_capMeshRenderer != null) _capMeshRenderer.enabled = true;
    }

    private void OnDisable()
    {
        Handlers.Remove(this);
    }

    /// <summary>Takes the cap off if it is on, e.g. when a pipetting step needs this container open.</summary>
    public void OpenCap()
    {
        if (!canToggleCap || !capOn || cap == null) return;
        RemoveCap();
        capOn = false;
    }

    public void Click()
    {
        Debug.Log($"{this.gameObject.name} received click on CapHandler");
        if (canToggleCap)
        {
            if (capOn)
            {
                RemoveCap();
            }
            else
            {
                AddCap();
            }

            capOn = !capOn;
        }
        
    }

    private void RemoveCap()
    {
        if (placeCapAtUncappedTarget && uncappedTarget != null)
        {
            MoveCapToUncappedTarget();
        }
        else if (setAsideWhenNoTarget)
        {
            SetCapAside();
        }
        else
        {
            if (placeCapAtUncappedTarget)
                Debug.LogWarning($"{gameObject.name} tried to place cap on uncap, but no uncapped target was assigned. Falling back to pop-off behavior.", this);

            cap.transform.SetParent(null);

            var rb = cap.GetComponent<Rigidbody>();
            if (rb == null) rb = cap.AddComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.AddForce(rb.transform.TransformDirection(Vector3.forward) * removeForce, ForceMode.Impulse);
            rb.AddForce(rb.transform.TransformDirection(additionalForceDir) * additionalForceScale, ForceMode.Impulse);
        }

        if (_capMeshRenderer != null) _capMeshRenderer.enabled = true;
        Uncapped.Invoke();
    }

    private void AddCap()
    {
        RemoveCapRigidbody();
        cap.transform.SetParent(capParent.transform);
        cap.transform.localPosition = _cachedCapPos;
        cap.transform.localRotation = Quaternion.Euler(_cachedCapRot);
        cap.transform.localScale = _cachedLocalScale;
        if (_capMeshRenderer != null) _capMeshRenderer.enabled = true;
        Capped.Invoke();
        //_collider.includeLayers = _includePipetteLayerMask;
        //cap.GetComponent<Collider>().enabled = false;
    }

    private void MoveCapToUncappedTarget()
    {
        RemoveCapRigidbody();
        cap.transform.SetParent(parentToUncappedTarget ? uncappedTarget : null, true);
        cap.transform.SetPositionAndRotation(uncappedTarget.position, uncappedTarget.rotation);
    }

    private void SetCapAside()
    {
        RemoveCapRigidbody();

        Bounds body = GetBodyBounds();
        Bounds capBounds = GetCapBounds();
        Vector3 toCamera = Camera.main != null ? Camera.main.transform.position - body.center : transform.forward;
        toCamera.y = 0f;
        if (toCamera.sqrMagnitude < 0.0001f) toCamera = Vector3.forward;
        toCamera.Normalize();

        float gap = Mathf.Max(body.extents.x, body.extents.z) + Mathf.Max(capBounds.extents.x, capBounds.extents.z) + 0.01f;
        Vector3 position = body.center + toCamera * gap;
        // Rest the cap on the same surface as the container.
        position.y = body.min.y + (cap.transform.position.y - capBounds.min.y);

        cap.transform.SetParent(null, true);
        cap.transform.position = position;
    }

    private Bounds GetBodyBounds()
    {
        bool found = false;
        Bounds bounds = new Bounds(transform.position, Vector3.zero);
        foreach (var rend in GetComponentsInChildren<Renderer>())
        {
            if (rend.transform == cap.transform || rend.transform.IsChildOf(cap.transform)) continue;
            if (!found) { bounds = rend.bounds; found = true; }
            else bounds.Encapsulate(rend.bounds);
        }
        return bounds;
    }

    private Bounds GetCapBounds()
    {
        var rend = cap.GetComponentInChildren<Renderer>();
        return rend != null ? rend.bounds : new Bounds(cap.transform.position, Vector3.one * 0.02f);
    }

    private void RemoveCapRigidbody()
    {
        Rigidbody rb = cap.GetComponent<Rigidbody>();
        if (rb == null) return;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;
        Destroy(rb);
    }
}
