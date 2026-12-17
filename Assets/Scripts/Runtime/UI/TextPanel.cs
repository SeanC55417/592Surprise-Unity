using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

public class TextPanel : MonoBehaviour
{
    public enum PanelType { Instruction, Video, Question }

    public GameObject Panel;

    [Header("Instructions")]
    [SerializeField] private GameObject instructionCard;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI contentText;
    [SerializeField] private TextMeshProUGUI completeText;
    [SerializeField] private GameObject continueButtonObj;

    [Header("Video")]
    [SerializeField] private GameObject videoCard;
    [SerializeField] private VideoPlayerManager videoPlayerManager;
    [SerializeField] private TextMeshProUGUI videoTitleText;
    [SerializeField] private TextMeshProUGUI contentTextVideo;

    [Header("Question")]
    [SerializeField] private GameObject questionCard;
    [SerializeField] private ButtonTextSizeUnifier buttonTextSizeUnifier;
    [SerializeField] private TextMeshProUGUI questionText;
    [SerializeField] private List<QuestionOption> options = new List<QuestionOption>(4);
    [SerializeField] private GameObject checkAnswerButton;
    [SerializeField] private RectTransform QuestionContentRect;

    private bool freeFormAnswer = false;
    private int selectedAnswerIndex = -1;
    private int correctAnswerIndex = -1;
    private bool answeredCorrectly = false;
    private int incorrectAttempts = 0;

    [Header("Extra Settings")]
    public float scaleDuration = 0.5f;
    public Transform[] textLocations;

    private void OnEnable()
    {
        UIEvents.ScaleFloatingPanelTo.AddListener(ScalePanel);
        UIEvents.MoveFloatingPanelTo.AddListener(MovePanelPos);
        UIEvents.RotateFloatingPanelTo.AddListener(RotatePanel);
        UIEvents.SetCardType.AddListener(SetCardActive);

        UIEvents.SetFloatingPanelTitle.AddListener(SetPanelTitle);
        UIEvents.SetFloatingInstructionText.AddListener(SetPanelContentString);
        //UIEvents.SetFloatingCompletionText.AddListener(SetCompleteText);
        UIEvents.SetActiveFloatingPanelContinueButton.AddListener(ToggleContinue);

        UIEvents.SetVideoClip.AddListener(SetVideoClip);
        UIEvents.PlayVideo.AddListener(PlayVideo);
        UIEvents.SetFloatingVideoTitle.AddListener(SetVideoPanelTitle);
        // UIEvents.SetFloatingVideoText.AddListener(SetVideoText);

        UIEvents.SetFullQuestion.AddListener(SetQuestion);
        UIEvents.ChangeQuestionContentRect.AddListener(SetQuestionContent);
    }

    private void OnDisable()
    {
        UIEvents.ScaleFloatingPanelTo.RemoveListener(ScalePanel);
        UIEvents.MoveFloatingPanelTo.RemoveListener(MovePanelPos);
        UIEvents.RotateFloatingPanelTo.RemoveListener(RotatePanel);
        UIEvents.SetCardType.RemoveListener(SetCardActive);

        UIEvents.SetFloatingPanelTitle.RemoveListener(SetPanelTitle);
        UIEvents.SetFloatingInstructionText.RemoveListener(SetPanelContentString);
        UIEvents.SetActiveFloatingPanelContinueButton.RemoveListener(ToggleContinue);
        //UIEvents.SetFloatingCompletionText.RemoveListener(SetCompleteText);

        UIEvents.SetVideoClip.RemoveListener(SetVideoClip);
        UIEvents.PlayVideo.RemoveListener(PlayVideo);
        UIEvents.SetFloatingVideoTitle.RemoveListener(SetVideoPanelTitle);
        // UIEvents.SetFloatingVideoText.RemoveListener(SetVideoText);

        UIEvents.SetFullQuestion.RemoveListener(SetQuestion);
        UIEvents.ChangeQuestionContentRect.RemoveListener(SetQuestionContent);
    }

    /// <summary>
    /// Sets the UI element's anchored position (x,y,z) and size (width,height).
    /// - position: treated as anchoredPosition3D in the parent canvas' rect space.
    /// - size: applied to sizeDelta (width, height).
    /// </summary>
    public void SetQuestionContent(Vector3 position, Vector2 size)
    {
        if (QuestionContentRect == null)
        {
            Debug.LogWarning("QuestionContentRect is not assigned.");
            return;
        }

        // Position in the RectTransform's anchored space
        QuestionContentRect.anchoredPosition3D = position;

        // Width/Height via sizeDelta (independent of anchors)
        QuestionContentRect.sizeDelta = size;
    }

    public void PressContinue()
    {
        UIEvents.FloatingPanelContinueButtonPressed.Invoke();
    }

    public void SetCardActive(PanelType panelType)
    {
        _cardType = panelType;
        instructionCard.SetActive(panelType == PanelType.Instruction);
        videoCard.SetActive(panelType == PanelType.Video);
        questionCard.SetActive(panelType == PanelType.Question);
    }

    private void ToggleContinue(bool value)
    {
        _continueShown = value;
        continueButtonObj?.SetActive(value);
    }

    private void SetPanelTitle(string newTitle)
    {
        if (titleText != null)
            titleText.text = newTitle;
    }

    private void SetVideoPanelTitle(string newVideoTitle)
    {
        if (videoTitleText != null)
            videoTitleText.text = newVideoTitle;
    }

    private void SetPanelContentString(string newContent)
    {
        if (contentText != null)
            contentText.text = newContent;
    }

    private void SetCompleteText(string newContent)
    {
        if (contentText != null)
            completeText.text = newContent;
    }

    private void SetVideoText(string newContent)
    {
        if (contentText != null)
            contentTextVideo.text = newContent;
    }

    public void SetQuestion(string questionTextValue, string[] optionTexts, int correctIndex, bool freeform)
    {
        foreach (QuestionOption b in options)
        {
            SetButtonColor(b.button, Color.white);
        }
        
        questionText.text = questionTextValue;
        selectedAnswerIndex = -1;
        correctAnswerIndex = correctIndex;
        answeredCorrectly = false;
        incorrectAttempts = 0;
        freeFormAnswer = freeform;
        

        for (int i = 0; i < options.Count; i++)
        {
            int index = i;
            var option = options[i];
            var button = option.button;
            var image = button.GetComponent<Image>();
            var label = option.label;
            if (optionTexts[i] == "")
            {
                button.enabled = false;
            }
            else
            {
                button.enabled = true;
            }

            label.text = optionTexts[i];
            image.color = Color.white;

            button.interactable = true;
            button.onClick.RemoveAllListeners();

            var defaultColors = button.colors;
            defaultColors.normalColor = Color.white;
            defaultColors.highlightedColor = new Color(0.9f, 0.9f, 0.9f);
            defaultColors.pressedColor = new Color(0.75f, 0.75f, 0.75f);
            button.colors = defaultColors;

            button.onClick.AddListener(() =>
            {
                if (answeredCorrectly) return;

                selectedAnswerIndex = index;

                for (int j = 0; j < options.Count; j++)
                {
                    SetButtonColor(options[j].button, j == selectedAnswerIndex ? new Color(0.7f, 0.85f, 1f) : Color.white);
                }
            });
        }
        buttonTextSizeUnifier.UnifyButtonTextSizes();
        checkAnswerButton.SetActive(true);
        checkAnswerButton.GetComponent<Button>().onClick.RemoveAllListeners();
        checkAnswerButton.GetComponent<Button>().onClick.AddListener(CheckAnswer);
    }

    private void CheckAnswer()
    {
        
        if (answeredCorrectly || selectedAnswerIndex == -1) return;

        if (selectedAnswerIndex == correctAnswerIndex || freeFormAnswer)
        {
            if(freeFormAnswer)
            {
                Debug.Log("Freeform question answered");
                UIEvents.FreeFormQuestion.Invoke(selectedAnswerIndex);
            }
            else
                Debug.Log("Correct answer selected.");

            if (!freeFormAnswer)
                SetButtonColor(options[selectedAnswerIndex].button, Color.green);

            foreach (var opt in options)
                opt.button.interactable = false;

            checkAnswerButton.SetActive(false);
            answeredCorrectly = true;
            UIEvents.QuestionAnswered.Invoke(true, incorrectAttempts);
            UIEvents.QuestionComplete.Invoke();
        }
        else
        {
            incorrectAttempts++;
            Debug.Log($"Incorrect answer. Attempts: {incorrectAttempts}");
            if (!freeFormAnswer)
                SetButtonColor(options[selectedAnswerIndex].button, Color.red);

            selectedAnswerIndex = -1; // Require reselection
        }
    }

    private void SetButtonColor(Button btn, Color color)
    {
        /*
        var cb = btn.colors;
        cb.normalColor = color;
        cb.highlightedColor = color;
        cb.pressedColor = color * 0.9f;
        cb.disabledColor = color;
        btn.colors = cb;
        */
        btn.gameObject.GetComponent<Image>().color = color;
    }

    public void RotatePanel(Vector3 rot)
    {
        _worldRot = _spotRotation ?? Quaternion.Euler(rot);
        Panel.transform.rotation = _worldRot;
    }

    public void PanelLeave()
    {
        StartCoroutine(ScaleOverTime(Panel, Vector3.zero, scaleDuration));
    }

    public void PanelEnter(int positionIdx)
    {
        if (positionIdx >= 0 && positionIdx < textLocations.Length)
        {
            Panel.transform.SetLocalPositionAndRotation(
                textLocations[positionIdx].localPosition,
                textLocations[positionIdx].rotation
            );
            _worldLocalPos = textLocations[positionIdx].localPosition;
            _worldRot = textLocations[positionIdx].rotation;
            StartCoroutine(ScaleOverTime(Panel, textLocations[positionIdx].localScale, scaleDuration));
        }
    }

    private IEnumerator ScaleOverTime(GameObject obj, Vector3 targetScale, float duration)
    {
        Vector3 initialScale = obj.transform.localScale;
        float time = 0f;

        while (time < duration)
        {
            obj.transform.localScale = Vector3.Lerp(initialScale, targetScale, time / duration);
            time += Time.deltaTime;
            yield return null;
        }

        obj.transform.localScale = targetScale;
    }

    private bool _needBounce = false;
    private void MovePanelPos(Vector3 newPos)
    {
        if (TryLabCardSpot(out Pose spot)) { newPos = spot.position; _spotRotation = spot.rotation; }
        else _spotRotation = null;
        Panel.transform.localPosition = newPos;
        _worldLocalPos = newPos;
        _needBounce = true;
        
    }

    private void ScalePanel(float newScale)
    {
        Debug.Log($"Scaling UI panel to: {newScale}");
        Panel.transform.localScale = Vector3.one * newScale;
        _worldScale = newScale;
        if(_needBounce)
        {
            _needBounce = false;
            VFXScaleEffects.Instance.BounceInObject(Panel, Vector3.one * newScale);
        }
    }

    public void PanelMoveTo(int num) { }

    public void SetVideoClip(VideoClip clip)
    {
        videoPlayerManager.SetVideoClip(clip);
    }

    public void PlayVideo(bool play)
    {
        videoPlayerManager.PlayVideo(play);
    }

    // ================================================================== fixed card spot (PC)
    // Sean (2026-12-13): on PC the instruction card stays at one place in the world, over the lab's table, instead of
    // hopping between step anchors or sitting on the screen. The built labs (a "<Scene>Lab" or "PumpStation" root) get
    // one spot: centred over the back half of the bench, its lower edge 0.45 m above the bench top, turned to face
    // the player standing at the front of the bench. Close-up steps keep their own anchor, which their builder put in
    // the close-up view. Extraction, HPLC and MTT span several stations and keep their per-station anchors.

    private Quaternion? _spotRotation;
    private static string _spotScene;
    private static bool _spotFound;
    private static Vector3 _spotBase;      // centre of the card's lower edge
    private static Vector3 _spotFrom;      // where the player's eye is while working at the bench
    private static Vector3 _spotFocus;     // middle of the work surface

    private bool TryLabCardSpot(out Pose spot)
    {
        spot = default;
        if (UnityEngine.XR.XRSettings.isDeviceActive || DockOnScreen) return false;
        string scene = gameObject.scene.IsValid() && gameObject.scene.name != "DontDestroyOnLoad"
            ? gameObject.scene.name : UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (_spotScene != scene)
        {
            _spotScene = scene;
            _spotFound = FindSpot(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        }
        if (!_spotFound) return false;

        // A close-up has its own fixed camera pose: the card goes along the top of that view, over the work.
        SceneSequenceManager seq = SceneSequenceManager.Current;
        if (seq != null && seq.CurrentStep is PlanarInteractionStep poiStep)
            return TryCloseUpSpot(poiStep.PoiCameraPose, out spot);

        // Seen from where the player works, the card sits about 12 degrees above the middle of the work, behind it:
        // inside the view while they look at the bench, and above what is on it. Worked out each time from the
        // camera's current height, since the player's eye height differs between labs.
        float h = CardHeightAtScale(_worldScale);
        float eyeY = Camera.main != null ? Camera.main.transform.position.y : _spotFrom.y;
        if (PlayerController.Instance != null && Camera.main != null)
            eyeY = Mathf.Max(eyeY, PlayerController.Instance.transform.position.y + 1.5f);
        Vector3 eye = new Vector3(_spotFrom.x, eyeY, _spotFrom.z);
        Vector3 flat = _spotBase - eye; flat.y = 0f;
        float hc = flat.magnitude;
        Vector3 focusFlat = _spotFocus - eye; focusFlat.y = 0f;
        float elevation = Mathf.Atan2(_spotFocus.y - eye.y, Mathf.Max(focusFlat.magnitude, 0.1f)) + 12f * Mathf.Deg2Rad;
        float centreY = eye.y + Mathf.Tan(elevation) * hc;
        centreY = Mathf.Max(centreY, _spotBase.y + h * 0.5f); // lower edge stays clear of the work
        Vector3 centre = new Vector3(_spotBase.x, centreY, _spotBase.z);
        Vector3 look = centre - eye;
        if (look.sqrMagnitude < 1e-4f) return false;
        spot = new Pose(Panel.transform.parent != null ? Panel.transform.parent.InverseTransformPoint(centre) : centre,
            Quaternion.LookRotation(look.normalized, Vector3.up));
        return true;
    }

    private float CardHeightAtScale(float scale) => CardSizeAtScale(scale).y;

    /// <summary>The instruction card's world width and height once the panel is at this scale.</summary>
    private Vector2 CardSizeAtScale(float scale)
    {
        var card = (instructionCard != null ? instructionCard.transform : Panel.transform) as RectTransform;
        if (card == null) return new Vector2(0.9f, 0.5f);
        // The card's size in the panel's own units, from local scales (the panel itself may be mid-tween, even at 0).
        Vector2 size = card.rect.size;
        for (Transform t = card; t != null && t != Panel.transform; t = t.parent)
            size = Vector2.Scale(size, new Vector2(t.localScale.x, t.localScale.y));
        float parent = Panel.transform.parent != null ? Panel.transform.parent.lossyScale.y : 1f;
        size *= scale * parent;
        if (size.x < 0.01f || size.y < 0.01f || size.x > 10f || size.y > 10f) return new Vector2(0.9f, 0.5f);
        return size;
    }

    /// <summary>
    /// For a close-up: a pose in front of the close-up camera that puts the card across the top of the view, near
    /// enough to read and clear of the middle of the view, where the parts are worked.
    /// </summary>
    private bool TryCloseUpSpot(Transform view, out Pose spot)
    {
        spot = default;
        Camera cam = Camera.main;
        if (view == null || cam == null) return false;
        Vector2 size = CardSizeAtScale(_worldScale);
        float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float aspect = cam.aspect > 0.1f ? cam.aspect : 16f / 9f;
        // Far enough that the card takes at most a quarter of the view's height and 80% of its width.
        float d = Mathf.Max(size.y / (0.25f * 2f * tanV), size.x / (0.8f * 2f * tanV * aspect), 0.3f);
        float topEdge = d * tanV * 0.94f;
        Vector3 centre = view.position + view.forward * d + view.up * (topEdge - size.y * 0.5f);
        spot = new Pose(Panel.transform.parent != null ? Panel.transform.parent.InverseTransformPoint(centre) : centre,
            Quaternion.LookRotation(view.forward, view.up));
        return true;
    }

    private static bool FindSpot(UnityEngine.SceneManagement.Scene scene)
    {
        if (!scene.IsValid()) return false;
        Transform rig = null;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name == scene.name + "Lab" || root.name == "PumpStation") { rig = root.transform; break; }
        if (rig == null) return false;

        // The work surface: the bench (or exam table), else everything in the station.
        Bounds work = default;
        bool have = false;
        foreach (Transform t in rig.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != "Bench" && t.name != "ExamTable") continue;
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (!have) { work = r.bounds; have = true; } else work.Encapsulate(r.bounds);
            }
            if (have) break;
        }
        if (!have)
            foreach (Renderer r in rig.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.bounds.size.magnitude > 20f) continue;
                if (!have) { work = r.bounds; have = true; } else work.Encapsulate(r.bounds);
            }
        if (!have) return false;

        // Which side the player works from: toward where they start.
        Vector3 player = PlayerController.Instance != null ? PlayerController.Instance.transform.position : work.center - rig.forward * 5f;
        Vector3 toPlayer = player - work.center;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < 1e-4f) toPlayer = -rig.forward;
        toPlayer.Normalize();
        float halfDepth = Mathf.Abs(Vector3.Dot(work.extents, new Vector3(Mathf.Abs(toPlayer.x), 0f, Mathf.Abs(toPlayer.z))));
        float top = work.max.y;
        // A bench stands under the work; a pump station has no bench, so its "top" is the machine itself.
        bool bench = work.size.y < 2.5f;
        Vector3 c = new Vector3(work.center.x, 0f, work.center.z);
        _spotBase = c - toPlayer * (halfDepth * 0.5f) + Vector3.up * (bench ? top + 0.15f : top + 0.1f);
        _spotFocus = new Vector3(c.x, bench ? top : work.center.y, c.z);
        float eye = Camera.main != null && PlayerController.Instance != null
            ? Camera.main.transform.position.y - PlayerController.Instance.transform.position.y + player.y : 2.25f;
        _spotFrom = c + toPlayer * (halfDepth + 1.0f) + Vector3.up * Mathf.Max(eye, 1.5f);
        Debug.Log($"[TextPanel] {scene.name}: instruction card spot {_spotBase} (work area {work.center}, size {work.size}), seen from {_spotFrom}");
        return true;
    }

    // ================================================================== screen dock (PC)
    // On PC the instruction card is pinned to the top-left corner of the view instead of floating at the step's
    // anchor, so it never sits between the player and what they are working on (close-up POI views included).
    // Question/video cards and cards with a Continue button stay in the world, where the player can click them.
    // Toggle at runtime with F6 (StudyManager); the setting lasts for the session.

    public static bool DockOnScreen = false; // Sean (2026-12-13): keep the card in the world over the bench

    [Header("Screen dock (PC)")]
    [SerializeField, Range(0.15f, 0.5f)] private float dockWidthOfView = 0.28f;
    [SerializeField, Range(0.2f, 0.8f)] private float dockMaxHeightOfView = 0.45f;

    private PanelType _cardType = PanelType.Instruction;
    private bool _continueShown;
    private bool _docked;
    private bool _haveWorldPose;
    private Vector3 _worldLocalPos;
    private Quaternion _worldRot;
    private float _worldScale = 1f;     // scale the step asked for (ScalePanel)
    private float _externalScale = 1f;  // scale others last wrote (bounce, enter/leave tweens)
    private float _lastDockScale = -1f;

    private bool ShouldDock()
    {
        if (!DockOnScreen || Panel == null || !Panel.activeInHierarchy) return false;
        if (_cardType != PanelType.Instruction || _continueShown) return false;
        if (UnityEngine.XR.XRSettings.isDeviceActive) return false;
        return Camera.main != null;
    }

    private void LateUpdate()
    {
        if (Panel == null) return;
        UpdateCaption();
        Transform t = Panel.transform;
        if (!_haveWorldPose)
        {
            _worldLocalPos = t.localPosition;
            _worldRot = t.rotation;
            _worldScale = _externalScale = t.localScale.x;
            _haveWorldPose = true;
        }

        // Anything that changed the scale since our last write (bounce in, scale out) is the step's own animation.
        float current = t.localScale.x;
        if (!_docked || !Mathf.Approximately(current, _lastDockScale)) _externalScale = current;

        bool dock = ShouldDock();
        if (dock) Dock(Camera.main);
        else if (_docked)
        {
            t.localPosition = _worldLocalPos;
            t.rotation = _worldRot;
            t.localScale = Vector3.one * _externalScale;
        }
        _docked = dock;
    }

    private void Dock(Camera cam)
    {
        Transform t = Panel.transform;
        Transform c = cam.transform;
        float d = cam.nearClipPlane * 1.1f;
        float viewH = 2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float viewW = viewH * cam.aspect;

        var card = (instructionCard != null ? instructionCard.transform : t) as RectTransform;
        if (card == null) return;

        // Measure the card at unit scale in camera space.
        float parentScale = t.parent != null ? t.parent.lossyScale.x : 1f;
        t.rotation = c.rotation;
        t.position = c.position + c.forward * d;
        t.localScale = Vector3.one / Mathf.Max(parentScale, 1e-6f);
        var corners = new Vector3[4];
        card.GetWorldCorners(corners);
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        Vector3 origin = c.position + c.forward * d;
        foreach (Vector3 w in corners)
        {
            Vector3 v = w - origin;
            float x = Vector3.Dot(v, c.right), y = Vector3.Dot(v, c.up);
            minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
            minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
        }
        float w1 = maxX - minX, h1 = maxY - minY;
        if (w1 <= 1e-6f || h1 <= 1e-6f) return;

        float s = Mathf.Min(viewW * dockWidthOfView / w1, viewH * dockMaxHeightOfView / h1);
        float factor = _worldScale > 1e-5f ? Mathf.Clamp(_externalScale / _worldScale, 0f, 1.5f) : 0f;
        float scale = s * factor;

        float margin = viewH * 0.025f;
        float dx = (-viewW * 0.5f + margin) - minX * s;
        float dy = (viewH * 0.5f - margin) - maxY * s;
        t.position = origin + c.right * dx + c.up * dy;
        t.localScale = Vector3.one * (scale / Mathf.Max(parentScale, 1e-6f));
        _lastDockScale = t.localScale.x;
    }

    // ================================================================== screen caption (PC)
    // Sean (2026-12-13): on PC the floating panel is gone; the step's title and instruction show as a caption along the
    // top of the screen, so they stay readable in close-up (POI) views too. Continue is the Enter key, or the
    // caption's button while the cursor is free. VR keeps the floating panel.

    public static bool CaptionOnScreen = true;

    private GameObject _captionRoot;
    private TextMeshProUGUI _captionText;
    private GameObject _captionContinue;
    private string _captionShown;
    private Canvas[] _panelCanvases;
    private Collider[] _panelColliders;
    private bool _panelHidden;

    private static readonly System.Text.RegularExpressions.Regex ClickContinue = new(
        @"(click|press|hit|select)\s+(the\s+)?""?continue""?(\s+button)?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private bool UseCaption => CaptionOnScreen && !UnityEngine.XR.XRSettings.isDeviceActive;

    private void UpdateCaption()
    {
        bool use = UseCaption;
        HideWorldPanel(use);
        if (!use)
        {
            if (_captionRoot != null) _captionRoot.SetActive(false);
            return;
        }
        if (_captionRoot == null) BuildCaption();

        bool show = Panel.activeInHierarchy && _cardType == PanelType.Instruction &&
                    Panel.transform.localScale.x > 0.01f && instructionCard != null && instructionCard.activeSelf;
        string title = titleText != null ? titleText.text : "";
        string body = contentText != null ? contentText.text : "";
        if (string.IsNullOrWhiteSpace(body) || body == "[INSTRUCTION_TEXT]") body = "";
        if (show && string.IsNullOrWhiteSpace(title) && body.Length == 0) show = false;
        _captionRoot.SetActive(show);
        _captionContinue.SetActive(show && _continueShown);
        if (!show) return;

        var bar = (RectTransform)_captionText.transform.parent;
        float margin = StudyManager.Instance != null && StudyManager.Instance.OverlayVisible
            ? 94f / _captionText.canvas.scaleFactor : 28f;
        bar.anchoredPosition = Vector2.down * margin;

        body = ClickContinue.Replace(body, "press Enter");
        string text = string.IsNullOrWhiteSpace(title) ? body : $"<b><color=#9fd8ff>{title}</color></b>\n{body}";
        if (text != _captionShown)
        {
            _captionShown = text;
            _captionText.text = text;
        }

        if (_continueShown && EnterPressed()) PressContinueFromCaption();
    }

    private static bool EnterPressed()
    {
        foreach (UnityEngine.InputSystem.InputDevice d in UnityEngine.InputSystem.InputSystem.devices)
            if (d is UnityEngine.InputSystem.Keyboard k && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame))
                return true;
        return false;
    }

    private void PressContinueFromCaption()
    {
        // Same as clicking the panel's own Continue button, so every listener on it runs.
        Button b = continueButtonObj != null ? continueButtonObj.GetComponent<Button>() : null;
        if (b != null) b.onClick.Invoke();
        else PressContinue();
    }

    /// <summary>Turns the floating panel's canvases and click colliders off (or back on), so it is neither seen nor hit.</summary>
    private void HideWorldPanel(bool hide)
    {
        if (_panelCanvases == null)
        {
            _panelCanvases = Panel.GetComponentsInChildren<Canvas>(true);
            _panelColliders = Panel.GetComponentsInChildren<Collider>(true);
        }
        if (hide == _panelHidden && !hide) return;
        foreach (Canvas c in _panelCanvases) if (c != null && c.enabled == hide) c.enabled = !hide;
        foreach (Collider c in _panelColliders) if (c != null && c.enabled == hide) c.enabled = !hide;
        _panelHidden = hide;
    }

    private void BuildCaption()
    {
        _captionRoot = new GameObject("InstructionCaption");
        var canvas = _captionRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;
        var scaler = _captionRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        _captionRoot.AddComponent<GraphicRaycaster>();

        var bar = new GameObject("Bar", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        bar.transform.SetParent(_captionRoot.transform, false);
        var rt = (RectTransform)bar.transform;
        rt.anchorMin = new Vector2(0.14f, 1f);
        rt.anchorMax = new Vector2(0.86f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -28f);
        var bg = bar.GetComponent<Image>();
        bg.color = new Color(0.04f, 0.07f, 0.11f, 0.8f);
        bg.raycastTarget = false;
        var layout = bar.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(32, 32, 18, 18);
        layout.spacing = 10f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;
        bar.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(bar.transform, false);
        _captionText = textGo.AddComponent<TextMeshProUGUI>();
        if (contentText != null) _captionText.font = contentText.font;
        _captionText.fontSize = 32;
        _captionText.color = Color.white;
        _captionText.alignment = TextAlignmentOptions.Center;
        _captionText.richText = true;
        _captionText.raycastTarget = false;

        _captionContinue = new GameObject("Continue", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        _captionContinue.transform.SetParent(bar.transform, false);
        var le = _captionContinue.GetComponent<LayoutElement>();
        le.preferredHeight = 52f;
        le.flexibleWidth = 0f;
        _captionContinue.GetComponent<Image>().color = new Color(0.16f, 0.52f, 0.86f, 0.95f);
        _captionContinue.GetComponent<Button>().onClick.AddListener(PressContinueFromCaption);
        var labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(_captionContinue.transform, false);
        var label = labelGo.AddComponent<TextMeshProUGUI>();
        if (contentText != null) label.font = contentText.font;
        label.text = "Continue  <size=80%>[Enter]</size>";
        label.fontSize = 28;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        var lrt = (RectTransform)labelGo.transform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = lrt.offsetMax = Vector2.zero;

        _captionRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_captionRoot != null) Destroy(_captionRoot);
    }
}
