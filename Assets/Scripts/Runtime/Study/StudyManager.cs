using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Owns the hypothetical participant (code + group), decides which labs get the surprise, and inserts the
/// surprise step into each lab's sequence when the lab loads. Created automatically before the first scene,
/// survives scene loads.
///
/// A study run (started from the Menu panel, StartStudy) walks a fixed list of stops:
/// Practice > every lab in StudyConfig order > Assessment (recall) > unguided replays > Assessment
/// (event questions) > End. Each scene moves on by calling Advance (labs do it on their own when their sequence ends).
///
/// Debug keys: F1 overlay (hidden by default), F2 switch group, F3 surprise override, F4 skip current step,
/// F5 next study scene, F6 instruction card docked to the screen corner vs floating in the world.
/// </summary>
public class StudyManager : MonoBehaviour
{
    public enum Group { A, B }
    public enum SurpriseOverride { FollowGroup, AlwaysOn, AlwaysOff }
    public enum StopKind { Practice, Lab, Recall, Replay, Events, End }

    [System.Serializable]
    public class Stop
    {
        public StopKind kind;
        public string scene;
        public Stop(StopKind kind, string scene) { this.kind = kind; this.scene = scene; }
    }

    public static StudyManager Instance { get; private set; }

    public StudyConfig Config { get; private set; }
    public string ParticipantId;
    public Group ParticipantGroup = Group.A;
    public SurpriseOverride Override = SurpriseOverride.FollowGroup;

    public StudyLab ActiveLab { get; private set; }

    private readonly List<Stop> _stops = new();
    private int _stopIndex = -1;
    private bool _advancing;
    private bool _replaying;

    /// <summary>True from StartStudy until the End scene (or the player leaves to the Menu).</summary>
    public bool StudyRunning => _stopIndex >= 0 && _stopIndex < _stops.Count;
    public Stop CurrentStop => StudyRunning ? _stops[_stopIndex] : null;
    public IReadOnlyList<Stop> Stops => _stops;
    /// <summary>Labs the participant did in this run, in order (what the assessment asks about).</summary>
    public List<string> LabsInRun { get; } = new();

    public bool OverlayVisible => _showOverlay;
    private bool _showOverlay = false; // researcher overlay + the player's key hints; F1 shows them
    private GUIStyle _overlayStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        new GameObject(nameof(StudyManager)).AddComponent<StudyManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        StudyModeSettings.Reset();
        Config = Resources.Load<StudyConfig>("StudyConfig");
        if (Config == null)
            Debug.LogWarning("StudyManager: no Resources/StudyConfig asset, so no lab will get a surprise.");

        ParticipantId = $"P{Random.Range(1000, 10000)}";
        StudyLogger.BeginSession(ParticipantId, ParticipantGroup.ToString());

        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneSequenceManager.SequenceFinished += OnSequenceFinished;
    }

    // With "Enter Play Mode Options" on (this project), static state survives play sessions and the open scene isn't
    // reloaded, so sceneLoaded may never fire for it. Handle it here if it was missed.
    private int _handledScene = -1;

    private void Start()
    {
        Scene active = SceneManager.GetActiveScene();
        if (active.handle != _handledScene) OnSceneLoaded(active, LoadSceneMode.Single);
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneSequenceManager.SequenceFinished -= OnSequenceFinished;
    }

    private void OnApplicationQuit()
    {
        StudyLogger.EndLab();
        StudyLogger.Save();
    }

    /// <summary>Group A: surprise on labs 1, 3, 5... Group B: labs 2, 4, 6...</summary>
    public bool IsSurpriseLab(string sceneName)
    {
        switch (Override)
        {
            case SurpriseOverride.AlwaysOn: return true;
            case SurpriseOverride.AlwaysOff: return false;
        }

        int index = Config != null ? Config.IndexOf(sceneName) : -1;
        if (index < 0) return false;

        bool oddPosition = (index + 1) % 2 == 1;
        return ParticipantGroup == Group.A ? oddPosition : !oddPosition;
    }

    public bool IsSurpriseOnForActiveLab()
    {
        return ActiveLab != null && !_replaying && IsSurpriseLab(ActiveLab.sceneName);
    }

    // ------------------------------------------------------------------ study flow

    public void StartStudy(string participantId, Group group)
    {
        if (!string.IsNullOrWhiteSpace(participantId)) ParticipantId = participantId.Trim();
        ParticipantGroup = group;
        Override = SurpriseOverride.FollowGroup;
        StudyLogger.BeginSession(ParticipantId, ParticipantGroup.ToString());

        _stops.Clear();
        LabsInRun.Clear();
        if (Config == null) { Debug.LogError("StudyManager: no StudyConfig, so there is nothing to run."); return; }

        AddStop(StopKind.Practice, Config.practiceScene);
        foreach (StudyLab lab in Config.labs)
            if (AddStop(StopKind.Lab, lab.sceneName)) LabsInRun.Add(lab.sceneName);
        AddStop(StopKind.Recall, Config.assessmentScene);
        foreach (string lab in PickReplayLabs())
            AddStop(StopKind.Replay, lab);
        AddStop(StopKind.Events, Config.assessmentScene);
        AddStop(StopKind.End, Config.endScene);

        Debug.Log($"[Study] {ParticipantId} group {ParticipantGroup}: " + string.Join(" > ", _stops.ConvertAll(st => $"{st.kind}:{st.scene}")));
        _stopIndex = -1;
        Advance();
    }

    /// <summary>Loads the next stop of the run. Safe to call more than once per scene; only the first call counts.</summary>
    public void Advance()
    {
        if (_advancing) return;
        if (_stopIndex >= _stops.Count - 1)
        {
            EndStudy();
            SceneManager.LoadScene("Menu");
            return;
        }

        _advancing = true;
        _stopIndex++;
        SceneManager.LoadScene(_stops[_stopIndex].scene);
    }

    public void EndStudy()
    {
        StudyLogger.EndLab();
        StudyLogger.Save();
        _stopIndex = -1;
        _replaying = false;
        StudyModeSettings.Reset();
    }

    /// <summary>
    /// Called by LoadingScreen for every scene load. During a study run a lab's own "go to the next lab" load is sent
    /// to the run's next stop instead; reloading the same scene or going back to the Menu are left alone.
    /// </summary>
    public static string RedirectScene(string requested)
    {
        StudyManager m = Instance;
        if (m == null || !m.StudyRunning) return requested;
        if (requested == SceneManager.GetActiveScene().name) return requested;
        if (requested == "Menu") { m.EndStudy(); return requested; }
        if (m._advancing || m._stopIndex >= m._stops.Count - 1) return requested;

        m._advancing = true;
        m._stopIndex++;
        Debug.Log($"[Study] '{requested}' redirected to the next study scene '{m._stops[m._stopIndex].scene}'.");
        return m._stops[m._stopIndex].scene;
    }

    private bool AddStop(StopKind kind, string scene)
    {
        if (string.IsNullOrEmpty(scene)) return false;
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogWarning($"StudyManager: '{scene}' is not in Build Settings, so the run skips it.");
            return false;
        }
        _stops.Add(new Stop(kind, scene));
        return true;
    }

    /// <summary>Half surprise labs, half routine labs, picked per participant so every lab gets replayed by someone.</summary>
    private List<string> PickReplayLabs()
    {
        var surprise = LabsInRun.FindAll(IsSurpriseLab);
        var routine = LabsInRun.FindAll(lab => !IsSurpriseLab(lab));
        var rng = new System.Random(ParticipantId.GetHashCode());
        var picked = new List<string>();
        for (int i = 0; i < Config.replayLabCount; i++)
        {
            List<string> pool = i % 2 == 0 ? surprise : routine;
            if (pool.Count == 0) pool = i % 2 == 0 ? routine : surprise;
            if (pool.Count == 0) break;
            int at = rng.Next(pool.Count);
            picked.Add(pool[at]);
            pool.RemoveAt(at);
        }
        return picked;
    }

    private void OnSequenceFinished()
    {
        Stop stop = CurrentStop;
        if (stop == null || stop.kind == StopKind.Recall || stop.kind == StopKind.Events || stop.kind == StopKind.End) return;
        StartCoroutine(AdvanceAfter(Config.secondsBetweenScenes, _stopIndex));
    }

    private IEnumerator AdvanceAfter(float seconds, int stopIndex)
    {
        yield return new WaitForSecondsRealtime(seconds);
        if (_stopIndex == stopIndex) Advance();
    }

    public void SetGroup(Group group)
    {
        ParticipantGroup = group;
        StudyLogger.SetGroup(group.ToString());
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // The background garden loads additively under every lab; only single loads change the lab.
        if (mode == LoadSceneMode.Additive) return;
        _handledScene = scene.handle;
        ApplyOverlayVisibility();

        StudyLogger.EndLab();
        StudyLogger.Save();

        _advancing = false;
        Stop stop = CurrentStop;
        if (stop != null && stop.scene != scene.name)
        {
            // Something outside the flow loaded a scene (e.g. the escape menu restarted elsewhere); stop the run.
            Debug.LogWarning($"[Study] '{scene.name}' is not the run's next scene '{stop.scene}'; the study run has ended.");
            EndStudy();
            stop = null;
        }

        _replaying = stop != null && stop.kind == StopKind.Replay;
        StudyModeSettings.Reset();

        ActiveLab = Config != null ? Config.Find(scene.name) : null;
        if (ActiveLab == null) return;

        if (stop != null)
            StudyModeSettings.Apply(FindSequence(scene), Config.skipQuestionSteps, _replaying);

        if (_replaying)
        {
            StudyLogger.BeginLab(ActiveLab.sceneName + " (replay)", Config.IndexOf(scene.name) + 1, false);
            StartCoroutine(AdvanceAfter(Config.replayMinutes * 60f, _stopIndex));
            return;
        }

        StudyLogger.BeginLab(ActiveLab.sceneName, Config.IndexOf(scene.name) + 1, IsSurpriseLab(scene.name));
        InsertSurpriseStep(scene, ActiveLab);
    }

    private void InsertSurpriseStep(Scene scene, StudyLab lab)
    {
        SceneSequenceManager sequence = FindSequence(scene);
        if (sequence == null)
        {
            Debug.LogWarning($"StudyManager: {scene.name} has no SceneSequenceManager.");
            return;
        }

        foreach (SequenceStep step in sequence.Steps)
        {
            if (step is SurpriseEventStep) return; // placed by hand in the scene
        }

        SequenceStep trigger = null;
        foreach (SequenceStep step in sequence.Steps)
        {
            if (step != null && step.gameObject.name == lab.triggerStepName)
            {
                trigger = step;
                break;
            }
        }

        if (trigger == null)
        {
            Debug.LogError($"StudyManager: trigger step '{lab.triggerStepName}' is not in the {scene.name} sequence.");
            return;
        }

        SurpriseAnimation surprise = null;
        string[] names = (lab.surpriseTargetName ?? "").Split(',');
        GameObject target = FindInScene(scene, names[0].Trim());
        if (target != null)
        {
            var extras = new List<Transform>();
            for (int i = 1; i < names.Length; i++)
            {
                GameObject extra = FindInScene(scene, names[i].Trim());
                if (extra != null) extras.Add(extra.transform);
                else Debug.LogWarning($"StudyManager: surprise target '{names[i].Trim()}' not found in {scene.name}.");
            }

            surprise = target.GetComponent<SurpriseAnimation>();
            if (surprise == null)
            {
                surprise = target.AddComponent<SurpriseAnimation>();
                surprise.Configure(lab.surpriseMotion, extras);
            }
            else
            {
                surprise.alsoMove.AddRange(extras);
            }
        }
        else
        {
            Debug.LogWarning($"StudyManager: surprise target '{lab.surpriseTargetName}' not found in {scene.name}.");
        }

        var stepObject = new GameObject($"SurpriseEvent ({lab.sceneName})");
        stepObject.transform.SetParent(trigger.transform.parent, false);
        var surpriseStep = stepObject.AddComponent<SurpriseEventStep>();
        float seconds = lab.surpriseSeconds > 0 ? lab.surpriseSeconds : Config.defaultSurpriseSeconds;
        surpriseStep.Configure(trigger, surprise, seconds);

        if (!sequence.InsertStepAfter(trigger, surpriseStep))
            Debug.LogError($"StudyManager: could not insert the surprise step after '{trigger.name}'.");
    }

    /// <summary>The scene's own sequence, found directly: SceneSequenceManager.Current can still point at the last
    /// scene's (destroyed) manager when this runs, e.g. with domain reload turned off in Enter Play Mode settings.</summary>
    private static SceneSequenceManager FindSequence(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            var sequence = root.GetComponentInChildren<SceneSequenceManager>(true);
            if (sequence != null) return sequence;
        }
        // Fallback for a sequence that was moved out of its scene (e.g. under a DontDestroyOnLoad root).
        SceneSequenceManager current = SceneSequenceManager.Current;
        return current != null && current.isActiveAndEnabled ? current : null;
    }

    private static GameObject FindInScene(Scene scene, string objectName)
    {
        if (string.IsNullOrEmpty(objectName)) return null;

        var stack = new Stack<Transform>();
        foreach (GameObject root in scene.GetRootGameObjects())
            stack.Push(root.transform);

        while (stack.Count > 0)
        {
            Transform current = stack.Pop();
            if (current.name == objectName) return current.gameObject;
            foreach (Transform child in current)
                stack.Push(child);
        }

        return null;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.f1Key.wasPressedThisFrame)
        {
            _showOverlay = !_showOverlay;
            ApplyOverlayVisibility();
        }

        if (keyboard.f6Key.wasPressedThisFrame)
            TextPanel.DockOnScreen = !TextPanel.DockOnScreen;

        if (keyboard.f2Key.wasPressedThisFrame)
            SetGroup(ParticipantGroup == Group.A ? Group.B : Group.A);

        if (keyboard.f3Key.wasPressedThisFrame)
            Override = (SurpriseOverride)(((int)Override + 1) % 3);

        if (keyboard.f4Key.wasPressedThisFrame && SceneSequenceManager.Current != null)
            SceneSequenceManager.Current.SkipToNextStep();

        if (keyboard.f5Key.wasPressedThisFrame && StudyRunning)
            Advance();
    }

    private string _codeField;

    // The PC player's "[M] Menu | [Esc] Free Cursor" hint follows the F1 overlay.
    private void ApplyOverlayVisibility()
    {
        foreach (var rt in FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (rt.name == "GlobalControls" && rt.gameObject.scene.IsValid())
                rt.gameObject.SetActive(_showOverlay);
    }

    private void OnGUI()
    {
        if (!_showOverlay) return;

        if (!StudyRunning && SceneManager.GetActiveScene().name == "Menu")
            DrawStartPanel();

        _overlayStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13 };

        string run = StudyRunning ? $"  |  Study {_stopIndex + 1}/{_stops.Count} {CurrentStop.kind}" : "";
        string lab = ActiveLab != null
            ? $"Lab {Config.IndexOf(ActiveLab.sceneName) + 1}/{Config.labs.Count} {ActiveLab.displayName}  |  Surprise {(IsSurpriseOnForActiveLab() ? "ON" : "off")}"
            : "Not in a study lab";
        string step = SceneSequenceManager.Current != null && SceneSequenceManager.Current.CurrentStep != null
            ? $"Step: {SceneSequenceManager.Current.CurrentStep.name}  ({StudyLogger.CurrentStepSeconds:0}s)  |  Lab time {StudyLogger.CurrentLabSeconds / 60f:0.0} min"
            : "";

        const float width = 560f;
        GUI.Box(new Rect(Screen.width - width - 10, 10, width, 74),
            $"{ParticipantId}  |  Group {ParticipantGroup}  |  Override {Override}{run}\n{lab}\n{step}\nF1 hide  F2 group  F3 override  F4 skip step  F5 next scene  F6 dock card {(TextPanel.DockOnScreen ? "on" : "off")}",
            _overlayStyle);
    }

    /// <summary>Menu panel: participant code, group, and the button that starts a study run.</summary>
    private void DrawStartPanel()
    {
        _codeField ??= ParticipantId;
        GUILayout.BeginArea(new Rect(20, 20, 320, 210), GUI.skin.box);
        GUILayout.Label("<b>Study run</b>", StudyGUI.Rich);
        GUILayout.Label("Participant code");
        _codeField = GUILayout.TextField(_codeField, 16);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Group", GUILayout.Width(60));
        if (GUILayout.Toggle(ParticipantGroup == Group.A, "A (odd labs)", GUI.skin.button)) SetGroup(Group.A);
        if (GUILayout.Toggle(ParticipantGroup == Group.B, "B (even labs)", GUI.skin.button)) SetGroup(Group.B);
        GUILayout.EndHorizontal();
        GUILayout.Space(8);
        if (GUILayout.Button("Start study (practice first)", GUILayout.Height(36)))
            StartStudy(_codeField, ParticipantGroup);
        GUILayout.Label($"{(Config != null ? Config.labs.Count : 0)} labs. The lab buttons on the right open one lab without the study run.", StudyGUI.Small);
        GUILayout.EndArea();
    }
}
