using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Management;

public class PlatformManager : MonoBehaviour
{
    [SerializeField] private GameObject[] VR_Objects;
    [SerializeField] private GameObject[] PC_Objects;
    [SerializeField] private GameObject[] WebGL_Objects;
    [SerializeField] private GameObject PC_EventSystem;

    [SerializeField] private bool initializeVRObjects = true;
    [SerializeField] private bool development = true;
    [SerializeField] private bool webglSameAsPC = true;

    [SerializeField] private float vrLODBias = 6f;
    [SerializeField] private float pcLODBias = 2f;
    [SerializeField] private float webglLODBias = 2f;

    private bool isWebGL;

    void Awake()
    {
        if (XRGeneralSettings.Instance?.Manager?.activeLoader != null)
        {
            if (PC_EventSystem == null)
            {
                Debug.LogWarning("Warning VR UI Will NOT work with PC Event System Active");
                return;
            }
            PC_EventSystem.SetActive(false);
        }
    }

    void Start()
    {
        if (Application.platform == RuntimePlatform.WebGLPlayer || webglSameAsPC && XRGeneralSettings.Instance?.Manager?.activeLoader == null)
        {
            isWebGL = true;
            Debug.Log("WEBGL Platform");
            QualitySettings.lodBias = webglLODBias;
            var webglActiveObjects = webglSameAsPC ? PC_Objects : WebGL_Objects;

            SetActiveObjects(VR_Objects, false, true);
            SetActiveObjects(webglActiveObjects, true, true);

            if (webglSameAsPC)
            {
                SetActiveObjects(PC_Objects, true, true);
            }
            return;
        }

        if (XRGeneralSettings.Instance?.Manager?.activeLoader != null)
        {
            QualitySettings.lodBias = vrLODBias;
            SetActiveObjects(VR_Objects);

            if (initializeVRObjects)
            {
                InitializeVRGrabbable();
                InitializeVRClickUI();
            }
        }
        else
        {
            QualitySettings.lodBias = pcLODBias;
            SetActiveObjects(PC_Objects);
            DestroyAllVRComponents();
        }
    }

    private void DestroyAllVRComponents()
    {
        XRGrabInteractable[] xRGrabInteractables = FindObjectsByType<XRGrabInteractable>(FindObjectsSortMode.None);
        foreach (XRGrabInteractable xRGrabInteractable in xRGrabInteractables)
        {
            Destroy(xRGrabInteractable);
        }
    }

    private void SetActiveObjects(GameObject[] objects)
    {
        SetActiveObjects(objects, true, false);
    }

    private void SetActiveObjects(GameObject[] objects, bool active, bool ignoreDevelopment)
    {
        if (!ignoreDevelopment && !development)
        {
            Debug.Log("Manually set player for application building. If still developing set development true");
            return;
        }

        if (objects == null)
        {
            return;
        }

        foreach (var obj in objects)
        {
            if (obj != null)
            {
                obj.SetActive(active);
            }
        }
    }

    private void InitializeVRGrabbable()
    {
        foreach (var grabbable in FindObjectsByType<GrabbableObject>(FindObjectsSortMode.None))
        {
            XRGrabInteractable grabInteractable;

            if (!grabbable.TryGetComponent(out grabInteractable))
            {
                grabInteractable = grabbable.gameObject.AddComponent<XRGrabInteractable>();
            }

            grabInteractable.enabled = grabbable.canGrab;
        }

        foreach (var xrGrabbable in FindObjectsByType<XRGrabInteractable>(FindObjectsSortMode.None))
        {
            xrGrabbable.selectExited.AddListener(_ =>
            {
                var go = xrGrabbable.gameObject;
                Debug.Log("SelectExited");
                if (go.TryGetComponent<GrabbableObject>(out var grabbable) && grabbable.GetKinematicBeforeGrab() && go.TryGetComponent<Rigidbody>(out var rb))
                {
                    Debug.Log("SelectExited: Kinematic False");
                    rb.isKinematic = false;
                    rb.useGravity = true;
                }
            });
        }
    }

    private void InitializeVRClickUI()
    {
        var pickup = FindFirstObjectByType<PickupObjectVR>();
        if (pickup == null)
        {
            Debug.LogWarning("PickupObjectVR not found in scene.");
            return;
        }

        foreach (var button in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = button.gameObject;

            var interactable = go.GetComponent<XRSimpleInteractable>() ?? go.AddComponent<XRSimpleInteractable>();

            interactable.activated.AddListener(_ => button.onClick.Invoke());

            interactable.hoverEntered.AddListener(args =>
            {
                var handInteractorGO = args.interactorObject.transform.parent.gameObject;
                bool isRightHand = handInteractorGO.name.ToLower().Contains("right");

                if (isRightHand)
                {
                    pickup.rightHoveredObject = go;
                }
                else
                {
                    pickup.leftHoveredObject = go;
                }
            });

            interactable.hoverExited.AddListener(args =>
            {
                var handInteractorGO = args.interactorObject.transform.parent.gameObject;
                bool isRightHand = handInteractorGO.name.ToLower().Contains("right");

                if (isRightHand && pickup.rightHoveredObject == go)
                {
                    pickup.rightHoveredObject = null;
                }
                else if (!isRightHand && pickup.leftHoveredObject == go)
                {
                    pickup.leftHoveredObject = null;
                }
            });
        }
    }
}