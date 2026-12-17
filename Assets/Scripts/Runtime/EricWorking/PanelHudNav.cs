using UnityEngine;
using UnityEngine.UI;

public class PanelHudNav : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private TextPanel TextPanel;
    [SerializeField] private Image SpriteArrow;  

    [Header("Appearance")]
    [SerializeField] private float SpriteOffsetZ = -45f;

    [Header("FOV / Visibility")]
    [SerializeField] private float FovLimitBeginShow = 60f;
    [SerializeField] private float FovLimitFullyOpaque = 90f;

    [Header("Arrow")]
    [SerializeField] private float RotationSmoothSpeed = 8f;
    [SerializeField] private float FadeSmoothSpeed = 8f;
    [SerializeField] private float AlphaStartDelay = 0.5f;

    // Runtime
    private Camera _mainCam;
    private Transform _textPanelTransform;
    private RectTransform _arrowRect;
    private float _currentAngle = 0f;
    private float _currentAlpha = 0f;
    private float _alphaDelayTimer = 0f;

    void Start()
    {
        _mainCam = Camera.main;
        TextPanel = TextPanel != null ? TextPanel : FindAnyObjectByType<TextPanel>();
        if (TextPanel== null)
        {
            Debug.LogError($"[{name}]: No TextPanel found.");
            return;
        }

        _textPanelTransform = TextPanel.transform;
        if (SpriteArrow != null) _arrowRect = SpriteArrow.rectTransform;

        // init current angle from rect so smoothing starts from current visual rotation
        if (_arrowRect != null) _currentAngle = _arrowRect.localEulerAngles.z;

        // init alpha from current sprite color
        if (SpriteArrow != null) _currentAlpha = SpriteArrow.color.a;

        // start delay timer
        _alphaDelayTimer = 0f;
    }

    void Update()
    {
        if (_mainCam == null || _textPanelTransform == null || _arrowRect == null || SpriteArrow == null) return;

        // World-space vector and angle from camera forward
        Vector3 toPanelWorld = _textPanelTransform.position - _mainCam.transform.position;
        float angleFromCenter = Vector3.Angle(_mainCam.transform.forward, toPanelWorld);

        // Use camera-local Z to detect "behind" correctly (was using world z before)
        float panelCamZ = _mainCam.transform.InverseTransformPoint(_textPanelTransform.position).z;
        bool isBehind = panelCamZ < 0f;

        // Convert world -> screen and if behind project to opposite side of screen
        Vector3 targetScreen = _mainCam.WorldToScreenPoint(_textPanelTransform.position);
        if (isBehind || targetScreen.z < 0f)
            targetScreen = new Vector3(Screen.width - targetScreen.x, Screen.height - targetScreen.y, Mathf.Abs(targetScreen.z));

        // Convert screen -> canvas local
        RectTransform canvasRect = SpriteArrow.canvas.GetComponent<RectTransform>();
        Camera canvasCam = SpriteArrow.canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : SpriteArrow.canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, (Vector2)targetScreen, canvasCam, out Vector2 targetLocal))
            return;

        Vector2 originLocal = _arrowRect.anchoredPosition;
        Vector2 dir = targetLocal - originLocal;
        if (dir.sqrMagnitude < 0.0001f) return;

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        float targetAngle = angle + SpriteOffsetZ;

        // Smooth rotation
        _currentAngle = Mathf.LerpAngle(_currentAngle, targetAngle, Time.deltaTime * RotationSmoothSpeed);
        _arrowRect.localEulerAngles = new Vector3(0f, 0f, _currentAngle);

        // Alpha: starts increasing at FovLimitBeginShow and is 1 at FovLimitFullyOpaque
        // Only update alpha after delay has passed
        _alphaDelayTimer += Time.deltaTime;
        if (_alphaDelayTimer >= AlphaStartDelay)
        {
            float targetAlpha = Mathf.Clamp01(Mathf.InverseLerp(FovLimitBeginShow, FovLimitFullyOpaque, angleFromCenter));
            // Smooth alpha to avoid pops when crossing behind/near edges
            _currentAlpha = Mathf.Lerp(_currentAlpha, targetAlpha, Time.deltaTime * FadeSmoothSpeed);
        }

        Color c = SpriteArrow.color;
        c.a = _currentAlpha;
        SpriteArrow.color = c;
    }
}
