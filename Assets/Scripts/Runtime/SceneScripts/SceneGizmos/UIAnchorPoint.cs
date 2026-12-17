using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;

public class UIAnchorPoint : MonoBehaviour
{
    protected SceneSequenceManager sceneSequenceManager => SceneSequenceManager.Current;

    public int stepSequenceNumber = 1;
    public int stackOffsetIndex = 0;

    [Header("Synced UIAnchorPoint Values")]
    [SerializeField] private float sphereScale = 1.33f;
    [SerializeField] private float textFontSize = 20f;
    [SerializeField] private float handleScale = 1.75f;
    [SerializeField] private Color activeTextColor = Color.white;
    [SerializeField] private Color inactiveTextColor = Color.red;
    [SerializeField] private bool relativeSceneNumbering = true;
    [SerializeField] private SequenceStep.PlatformType platformType = SequenceStep.PlatformType.Both;
    [SerializeField] private GameObject MenuGizmoPrefab;

    [HideInInspector][SerializeField] private GameObject _menuGizmo;
    [HideInInspector][SerializeField] private Mesh _menuGizmoMesh;
    [SerializeField] private bool enableUIGizmos;
    [SerializeField] private bool disableUIGizmos;

    private static bool _drawUIGizmo;
    

    private int stepNumberByOrder = 0;
    private Transform _transform;

    // Shared static values (synced across all instances)
    public static float SharedSphereScale = 1.33f;
    public static float SharedTextFontSize = 20f;
    public static float SharedHandleScale = 1.75f;
    public static Color SharedActiveTextColor = Color.white;
    public static Color SharedInactiveTextColor = Color.red;
    public static bool SharedRelativeNumbering = true;
    public static SequenceStep.PlatformType SharedPlatformType = SequenceStep.PlatformType.Both;

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (enableUIGizmos)
        {
            enableUIGizmos = false;
            _drawUIGizmo = true;
        }

        if (disableUIGizmos)
        {
            disableUIGizmos = false;
            _drawUIGizmo = false;
        }

        if (_menuGizmo == null)
        {
            if (MenuGizmoPrefab != null)
            {
                _menuGizmo = GameObject.Instantiate(MenuGizmoPrefab, this.transform.position, Quaternion.identity);
            }
        }

        if (_menuGizmoMesh == null)
        {
            _menuGizmoMesh = _menuGizmo.gameObject.GetComponentInChildren<MeshFilter>().sharedMesh;
            _menuGizmo.gameObject.GetComponentInChildren<MeshRenderer>().enabled = false;
        }

        if (_menuGizmo.transform.parent == null)
        {
            _menuGizmo.transform.SetParent(this.gameObject.transform);
        }
        
        _menuGizmo.gameObject.GetComponentInChildren<MeshRenderer>().enabled = false;
        
        SharedSphereScale = sphereScale;
        SharedTextFontSize = textFontSize;
        SharedHandleScale = handleScale;
        SharedActiveTextColor = activeTextColor;
        SharedInactiveTextColor = inactiveTextColor;
        SharedRelativeNumbering = relativeSceneNumbering;
        SharedPlatformType = platformType;

        List<UIAnchorPoint> anchorPoints = new(FindObjectsByType<UIAnchorPoint>(FindObjectsSortMode.None));

        if (!relativeSceneNumbering)
        {
            anchorPoints.Sort((a, b) => string.Compare(
                a.transform.parent != null ? a.transform.parent.name : null,
                b.transform.parent != null ? b.transform.parent.name : null
            ));
        }

        foreach (var anchor in anchorPoints)
        {
            if (anchor != this)
            {
                anchor.sphereScale = SharedSphereScale;
                anchor.textFontSize = SharedTextFontSize;
                anchor.handleScale = SharedHandleScale;
                anchor.activeTextColor = SharedActiveTextColor;
                anchor.inactiveTextColor = SharedInactiveTextColor;
                anchor.relativeSceneNumbering = SharedRelativeNumbering;
                anchor.platformType = SharedPlatformType;
            }

            if (!relativeSceneNumbering)
            {
                anchor.stepNumberByOrder = anchorPoints.IndexOf(anchor) + 1;
            }
        }

        SceneView.RepaintAll();
        
        SceneSequenceManager foundManager = FindAnyObjectByType<SceneSequenceManager>();
        if (foundManager != null)
        {
            foundManager.RefreshStepNumbers();
        }
    }

    private void OnDrawGizmos()
    {
        if (_transform == null)
            _transform = transform;

        // Draw the green sphere
        Gizmos.color = Color.green;
        Gizmos.DrawSphere(_transform.position, 0.1f * SharedSphereScale);

        // Draw the step number label
        var style = new GUIStyle
        {
            normal = { textColor = stepSequenceNumber == 0 ? inactiveTextColor : activeTextColor },
            fontSize = Mathf.RoundToInt(SharedTextFontSize),
            alignment = TextAnchor.MiddleCenter
        };

        float zoomScale = HandleUtility.GetHandleSize(_transform.position);
        float fontScaleFactor = SharedTextFontSize * 0.01f;

        const float baseStartOffset = 1.5f;
        const float baseSpacingPerStack = 1.2f;
        float minStartOffset = 0.175f * SharedSphereScale;

        float scaledStartOffset = Mathf.Max(baseStartOffset * zoomScale * fontScaleFactor, minStartOffset);
        float scaledStackOffset = baseSpacingPerStack * stackOffsetIndex * zoomScale * fontScaleFactor;
        float totalOffset = scaledStartOffset + scaledStackOffset;

        var sceneCam = SceneView.lastActiveSceneView?.camera;
        if (sceneCam == null)
            return;

        Vector3 camUp = sceneCam.transform.up;
        Vector3 camRight = sceneCam.transform.right;
        Vector3 labelPosition = _transform.position + camUp * totalOffset;

        var shadowStyle = new GUIStyle(style)
        {
            normal = { textColor = Color.black }
        };

        Vector3 shadowOffset = (camRight - camUp) * 0.01f * zoomScale;

        string labelText = relativeSceneNumbering ? stepSequenceNumber.ToString() : stepNumberByOrder.ToString();
        Handles.Label(labelPosition + shadowOffset, labelText, shadowStyle);
        Handles.Label(labelPosition, labelText, style);

        

        if (_menuGizmo != null && (_drawUIGizmo || Selection.activeObject == this.gameObject))
        {
            Gizmos.color = Color.cyan;
            Transform gizmoPanelTransform = _menuGizmo.transform.GetChild(0).transform;
            Vector3 menuGizmoPos = gizmoPanelTransform.transform.position;
            Vector3 menuGizmoScale = _menuGizmo.transform.localScale.x * gizmoPanelTransform.localScale;
        
            // Draw panel gizmo
            Gizmos.DrawMesh(_menuGizmoMesh, menuGizmoPos, transform.rotation, menuGizmoScale);
            
        }
        
    }

#endif
    public SequenceStep.PlatformType GetSharedPlatformType()
    {
        return SharedPlatformType;
    }
}
