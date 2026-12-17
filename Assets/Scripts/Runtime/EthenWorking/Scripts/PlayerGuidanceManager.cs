using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

/// <summary>
/// This manager controls player guidance visuals. It is responsible for two main features:
/// 1. Toggling floating text labels for all GrabbableObjects in the scene.
/// 2. Displaying and animating a floating arrow that points to a specific target object,
///    which is set via the PlayerEvents system.
/// </summary>
public class PlayerGuidanceManager : MonoBehaviour
{
    public static PlayerGuidanceManager Instance;
    public bool CurrentStepComplete = false;
    
    [Header("Level's Grabbable Object references, set via OnValidate")]
    public List<GrabbableObject> levelGrabbableObjects;
    
    [Header("Spawnable Prefabs")]
    [SerializeField] private GameObject nameObjectPrefab;
    [SerializeField] private GameObject arrowObjectPrefab;
    
    [Header("Current Guidance Arrow Pointer Data")]
    [SerializeField] private ArrowPointerData currentArrowPointerData;
    [SerializeField] private ArrowPointerEnableCriteria currentArrowPointerEnableCriteria;
    [SerializeField] private ArrowPointerDisableCriteria currentArrowPointerDisableCriteria;
    [SerializeField] private ArrowPointerMoveCriteria currentArrowPointerMoveCriteria;
    [SerializeField] private AnimationCurve defaultPointerAnimationCurve;
    
    
    private bool _showObjectNames = false;
    private GameObject _pointer;
    private bool _stepDisabled = false;
    
    


    public void ToggleObjectNames()
    {
        _showObjectNames = !_showObjectNames;
        PlayerEvents.ShowObjectNames.Invoke(_showObjectNames);
    }
    
    public void SetCurrentArrowPointer(ArrowPointerData pointerData)
    {
        pointerData.displayPointer = false;
        currentArrowPointerData = pointerData;
        
        if (_pointer == null)
        {
            _pointer = Instantiate(arrowObjectPrefab);
            _pointer.SetActive(false);
        }
        
        _pointer.SetActive(pointerData.displayPointer);
        
        if (pointerData.displayPointer)
        {
            if (pointerData.pointAtObject != null)
            {
                currentArrowPointerData = pointerData;
                currentArrowPointerData.SetPointerPos();
                _pointer.transform.position = currentArrowPointerData.pointerPos;
            }
            else
            {
                Debug.LogWarning("Sequence step enabling pointer with no object to point to. Did you forget to drag a reference?");
            }
        }
    }

    private void SetCurrentArrowPointerToggleCriteria(ArrowPointerEnableCriteria enableCriteria, ArrowPointerDisableCriteria disableCriteria, ArrowPointerMoveCriteria moveCriteria)
    {
        if (currentArrowPointerEnableCriteria != null && currentArrowPointerEnableCriteria.enableWhen != null)
        {
            foreach (ArrowPointerToggleType ew in currentArrowPointerEnableCriteria.enableWhen)
            {
                var prevEnableEvent = GetMatchingEvent(ew);
                prevEnableEvent.RemoveListener(CheckIfPointerShouldEnable);

            }
        }

        if (currentArrowPointerDisableCriteria != null && currentArrowPointerDisableCriteria.disableWhen != null)
        {
            foreach (ArrowPointerToggleType dw in currentArrowPointerDisableCriteria.disableWhen)
            {
                var prevDisableEvent = GetMatchingEvent(dw);
                prevDisableEvent.RemoveListener(CheckIfPointerShouldDisable);
            }
        }

        if (currentArrowPointerMoveCriteria != null && currentArrowPointerMoveCriteria.moveWhen != null)
        {
            foreach (ArrowPointerMovePair amp in currentArrowPointerMoveCriteria.moveWhen)
            {
                var prevMoveEvent = GetMatchingEvent(amp.moveCriteria);
                prevMoveEvent.RemoveListener(CheckIfPointerShouldMoveOnGrab);
                prevMoveEvent.RemoveListener(CheckIfPointerShouldMoveOnDrop);
                prevMoveEvent.RemoveListener(CheckIfPointerShouldMoveOnSnap);
                prevMoveEvent.RemoveListener(CheckIfPointerShouldMoveOnClick);
                
            }
        }

        
        currentArrowPointerEnableCriteria = enableCriteria;
        currentArrowPointerDisableCriteria = disableCriteria;
        currentArrowPointerMoveCriteria = moveCriteria;

        List<UnityEvent<GameObject>> enableEvents = new List<UnityEvent<GameObject>>();
        List<UnityEvent<GameObject>> disableEvents = new List<UnityEvent<GameObject>>();
        List<UnityEvent<GameObject>> moveEvents = new List<UnityEvent<GameObject>>();
        
        if (currentArrowPointerEnableCriteria != null && currentArrowPointerEnableCriteria.enableWhen != null)
        {
            foreach (ArrowPointerToggleType ew in currentArrowPointerEnableCriteria.enableWhen)
            {
                var enableEvent = GetMatchingEvent(ew);

                if (!enableEvents.Contains(enableEvent))
                {
                    enableEvents.Add(enableEvent);
                    enableEvent.AddListener(CheckIfPointerShouldEnable);
                }
            }
        }

        if (currentArrowPointerDisableCriteria != null && currentArrowPointerDisableCriteria.disableWhen != null)
        {
            foreach (ArrowPointerToggleType dw in currentArrowPointerDisableCriteria.disableWhen)
            {
                var disableEvent = GetMatchingEvent(dw);

                if (!disableEvents.Contains(disableEvent))
                {
                    enableEvents.Add(disableEvent);
                    disableEvent.AddListener(CheckIfPointerShouldDisable);
                }
            }
        }
        
        if (currentArrowPointerMoveCriteria != null && currentArrowPointerMoveCriteria.moveWhen != null)
        {
            foreach (ArrowPointerMovePair amp in currentArrowPointerMoveCriteria.moveWhen)
            {
                var moveEvent = GetMatchingEvent(amp.moveCriteria);
                if (!moveEvents.Contains(moveEvent))
                {
                    moveEvents.Add(moveEvent);
                    switch (_eventID)
                    {
                        case(0):
                            moveEvent.AddListener(CheckIfPointerShouldMoveOnGrab);
                            break;
                        case(1):
                            moveEvent.AddListener(CheckIfPointerShouldMoveOnDrop);
                            break;
                        case(2):
                            moveEvent.AddListener(CheckIfPointerShouldMoveOnSnap);
                            break;
                        case(3):
                            moveEvent.AddListener(CheckIfPointerShouldMoveOnClick);
                            break;
                        default:
                            // not yet supp
                            break;
                    }
                    //moveEvent.AddListener(CheckIfPointerShouldMove);
                }
            }
        }
    }

    private int _eventID = 0;
    private UnityEvent<GameObject> GetMatchingEvent(ArrowPointerToggleType toggleType)
    {
        
        switch (toggleType)
        {
            case(ArrowPointerToggleType.PlayerGrabbedObject):
                _eventID = 0;
                return PlayerEvents.PlayerGrabbedObject;
                break;
            case(ArrowPointerToggleType.PlayerDroppedObject):
                _eventID = 1;
                return PlayerEvents.PlayerDroppedObject;
                break;
            case(ArrowPointerToggleType.PlayerSnappedObject):
                _eventID = 2;
                return PlayerEvents.PlayerSnappedObjectGuidance;
                break;
            case(ArrowPointerToggleType.PlayerClickedObject):
                _eventID = 3;
                return PlayerEvents.PlayerClickedObject;
                break;
            default:
                _eventID = -1;
                Debug.LogError("Unhandled guidance toggle type, extend GetMatchingEvent class or check your typing!");
                break;
        }

        return null;
    }

    private void CheckIfPointerShouldEnable(GameObject obj)
    {
        Debug.Log("Checking if we should enable guidance arrow");
        if (currentArrowPointerEnableCriteria.gameObject == obj)
        {
            SetCurrentArrowPointer(currentArrowPointerData);
        }
    }

    private void CheckIfPointerShouldDisable(GameObject obj)
    {
        Debug.Log("Checking if we should disable guidance arrow");
        if (currentArrowPointerDisableCriteria.gameObject == obj)
        {
            TogglePointerActive(false);
        }
    }

    
    private void CheckIfPointerShouldMoveOnGrab(GameObject fromObj)
    {
        CheckIfPointerShouldMoveBase(fromObj, ArrowPointerToggleType.PlayerGrabbedObject);
    }
    private void CheckIfPointerShouldMoveOnDrop(GameObject fromObj)
    {
        CheckIfPointerShouldMoveBase(fromObj, ArrowPointerToggleType.PlayerDroppedObject);
    }
    
    private void CheckIfPointerShouldMoveOnSnap(GameObject fromObj)
    {
        CheckIfPointerShouldMoveBase(fromObj, ArrowPointerToggleType.PlayerSnappedObject);
    }
    
    private void CheckIfPointerShouldMoveOnClick(GameObject fromObj)
    {
        CheckIfPointerShouldMoveBase(fromObj, ArrowPointerToggleType.PlayerClickedObject);
    }

    private void CheckIfPointerShouldMoveBase(GameObject fromObj, ArrowPointerToggleType moveEventType)
    {
        foreach (ArrowPointerMovePair amp in currentArrowPointerMoveCriteria.moveWhen)
        {
            if (amp.eventObject == fromObj && amp.moveCriteria == moveEventType)
            {
                Debug.Log($"Moving arrow from {fromObj} to {amp.toObject}");
                currentArrowPointerData.pointAtObject = amp.toObject;
                currentArrowPointerData.SetPointerPos();
                return;
            }
            else
            {
                Debug.Log($"No matching move criteria for fromObj: {fromObj}");
            }
        }
    }
    

    private void OnValidate()
    {
        levelGrabbableObjects = GameObject.FindObjectsByType<GrabbableObject>(UnityEngine.FindObjectsSortMode.None).ToList();
    }

    private void Start()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Debug.LogError("Two instances of singleton PlayerGuidanceManager.cs!");
            Destroy(this);
        }
        
        //  Create and set our equipment/grabbable text references
        foreach (GrabbableObject go in levelGrabbableObjects)
        {
            CreateNameText(go);
            go.ToggleNameText(false);
        }
    }

    public void CreateNameText(GrabbableObject go)
    {
        if (go == null || nameObjectPrefab == null) return;
        var textObj = GameObject.Instantiate(nameObjectPrefab);
        go.SetNameTextReferences(textObj);
    }

    private void OnEnable()
    {
        //if(GlobalOptions.Instance.ArrowGuidance)
        //    ArrowSystemAddListeners();
        ArrowSystemAddListeners();
    }

    private void OnDisable()
    {
        // Can always try and remove listeners
        ArrowSystemRemoveListeners();
    }

    private void Update()
    {
        HandlePointerMovement();
    }

    private void ArrowSystemAddListeners()
    {
        PlayerEvents.SetArrowPointer.AddListener(SetCurrentArrowPointer);
        PlayerEvents.ToggleGuidanceArrow.AddListener(TogglePointerActive);
        PlayerEvents.SetArrowPointerToggleCriteria.AddListener(SetCurrentArrowPointerToggleCriteria);
    }

    private void ArrowSystemRemoveListeners()
    {
        PlayerEvents.SetArrowPointer.RemoveListener(SetCurrentArrowPointer);
        PlayerEvents.ToggleGuidanceArrow.RemoveListener(TogglePointerActive);
        PlayerEvents.SetArrowPointerToggleCriteria.RemoveListener(SetCurrentArrowPointerToggleCriteria);
    }

    private void HandlePointerMovement()
    {
        if (!currentArrowPointerData.displayPointer) return;
        if (!GlobalOptions.Instance.ArrowGuidance || CurrentStepComplete)
        {
            TogglePointerActive(false);
            return;
        }

        // var curPos = _pointer.transform.position;
        // var trackedPos = currentArrowPointerData.pointAtObject.transform.position;

        if (currentArrowPointerData.trackObject)
        {
            //curPos.x = trackedPos.x;
            //curPos.z = trackedPos.z;
            //_pointer.transform.position = curPos;
            currentArrowPointerData.SetPointerPos();
        }
        
        // Rotate
        Vector3 curRot = _pointer.transform.rotation.eulerAngles;
        curRot.y += currentArrowPointerData.rotationSpeed;
        _pointer.transform.rotation = Quaternion.Euler(curRot);
        
        // Height
        currentArrowPointerData.currentSamplePoint += currentArrowPointerData.bobSpeed * Time.deltaTime;
        currentArrowPointerData.currentSamplePoint -= Mathf.Floor(currentArrowPointerData.currentSamplePoint);
        float bobPoint = defaultPointerAnimationCurve.Evaluate(currentArrowPointerData.currentSamplePoint) * currentArrowPointerData.bobScale;
        Vector3 bobPosition = currentArrowPointerData.pointerPos;
        bobPosition.y += bobPoint;

        _pointer.transform.position = bobPosition;
    }

    private void TogglePointerActive(bool value)
    {
        if (!currentArrowPointerData.displayPointer) return;
        
        _pointer.SetActive(value);
    }
    
}

[System.Serializable]
public class ArrowPointerData
{
    
    public bool displayPointer;
    public GameObject pointAtObject;
    public bool trackObject;
    public Vector3 offset;
    public float rotationSpeed = 1.0f;
    public float bobSpeed = 0.75f;
    public float bobScale = 1.0f;
    [HideInInspector] public Vector3 pointerPos;
    [HideInInspector] public float currentSamplePoint = 0;

    public void SetPointerPos()
    {
        pointerPos = pointAtObject.transform.position + offset;
    }
}

public enum ArrowPointerToggleType
{
    PlayerGrabbedObject,
    PlayerDroppedObject,
    PlayerSnappedObject,
    PlayerClickedObject
}

[System.Serializable]
public class ArrowPointerEnableCriteria
{
    public List<ArrowPointerToggleType> enableWhen;
    public GameObject gameObject;
}


[System.Serializable]
public class ArrowPointerDisableCriteria
{
    public List<ArrowPointerToggleType> disableWhen;
    public GameObject gameObject;
}

[System.Serializable]
public class ArrowPointerMoveCriteria
{
    public List<ArrowPointerMovePair> moveWhen;
}

[System.Serializable]
public class ArrowPointerMovePair
{
    public ArrowPointerToggleType moveCriteria;
    [FormerlySerializedAs("fromObject")] public GameObject eventObject;
    public GameObject toObject;
}

[System.Serializable]
public class AssistedObjectMovementData
{
    public GameObject gameObject;
    public Transform moveToTransform;
    public bool kinematicOnMove;
}

