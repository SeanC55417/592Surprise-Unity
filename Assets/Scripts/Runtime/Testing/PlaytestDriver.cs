#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Users;

/// <summary>
/// Editor-only automated player (Tools > Study > Playtest). It plays the open lab the way a person would, through
/// the real input path: a virtual keyboard and mouse feed WASD, mouse look, left click (grab / click), E (equip),
/// F (use), Q/E (turn in a close-up), the scroll wheel (hold distance) and the cursor in close-up views. It walks
/// around furniture on a grid path, turns to look at what it needs, checks that the centre-screen ray really hits
/// it before clicking, and carries parts into their zones.
///
/// Pass 1 is a careful player: E to carry, surprise on. Pass 2 is a clumsier one: carries by holding the mouse,
/// detours, picks up the wrong thing, drops a part on the floor, clicks ahead of the instructions; surprise off.
///
/// Whatever the player cannot do within a time limit is logged as STUCK and then forced (as the old smoke test did),
/// so later steps still get tested. Errors, exceptions, falls through the floor and frame hitches are logged too.
/// Compiled into the editor only.
/// </summary>
public class PlaytestDriver : MonoBehaviour
{
    // ------------------------------------------------------------------ set by the editor runner
    public static int Pass = 1;
    public static Action<PlaytestDriver> Finished;

    public readonly StringBuilder Log = new();
    public readonly List<string> Findings = new();
    public readonly List<string> Errors = new();
    public string EndReason = "";
    public bool Done;
    public int StepsByPlayer, StepsForced, StepsAuto;
    public float Seconds => Time.realtimeSinceStartup - _t0;

    private const float StepTimeout = 75f, LabTimeout = 1500f;

    private PlayerController _pc;
    private CharacterController _cc;
    private Transform _cam;
    private SceneSequenceManager _seq;
    private float _t0;
    private float _floorY;
    private string _stepName = "(start)";
    private readonly System.Random _rng = new(1234);
    private bool _droppedOnFloorOnce, _wrongGrabOnce, _clickAheadOnce;
    private int _hitches;
    private readonly Dictionary<string, int> _errorCounts = new();
    private int _continuePresses;
    private int _clickLogs;

    // ================================================================== virtual input

    private Keyboard _kb;
    private Mouse _mouse;
    private readonly HashSet<Key> _keys = new();
    private bool _lmb, _rmb;
    private Vector2 _mousePos, _delta;
    private float _scroll;
    private InputSettings.BackgroundBehavior _savedBg;
    private InputSettings.EditorInputBehaviorInPlayMode _savedEditorInput;

    private void SetupInput()
    {
        _savedBg = InputSystem.settings.backgroundBehavior;
        _savedEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        Application.runInBackground = true;

        _kb = InputSystem.AddDevice<Keyboard>("PlaytestKeyboard");
        _mouse = InputSystem.AddDevice<Mouse>("PlaytestMouse");
        _mousePos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        PairDevices();
    }

    private void PairDevices()
    {
        if (_pc == null || _pc.PlayerInput == null) return;
        InputUser user = _pc.PlayerInput.user;
        if (!user.valid) return;
        if (!user.pairedDevices.Contains(_kb)) InputUser.PerformPairingWithDevice(_kb, user);
        if (!user.pairedDevices.Contains(_mouse)) InputUser.PerformPairingWithDevice(_mouse, user);
    }

    private void LateUpdate()
    {
        if (_kb == null) return;
        InputSystem.QueueStateEvent(_kb, new KeyboardState(_keys.ToArray()));
        var ms = new MouseState { position = _mousePos, delta = _delta, scroll = new Vector2(0f, _scroll) };
        if (_lmb) ms = ms.WithButton(MouseButton.Left);
        if (_rmb) ms = ms.WithButton(MouseButton.Right);
        InputSystem.QueueStateEvent(_mouse, ms);
        _delta = Vector2.zero;
        _scroll = 0f;
    }

    private string _labScene;
    private void OnSceneChanged(UnityEngine.SceneManagement.Scene _, UnityEngine.SceneManagement.Scene next)
    {
        if (Done || next.name == _labScene) return;
        StopAllCoroutines();
        Finish(_seqFinished ? "sequence finished" : $"the lab loaded scene {next.name} before its sequence finished");
    }

    private void OnDestroy()
    {
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnSceneChanged;
        Application.logMessageReceived -= OnLog;
        UIEvents.FloatingPanelContinueButtonPressed.RemoveListener(CountContinue);
        if (_kb != null) InputSystem.RemoveDevice(_kb);
        if (_mouse != null) InputSystem.RemoveDevice(_mouse);
        _kb = null;
        _mouse = null;
        InputSystem.settings.backgroundBehavior = _savedBg;
        InputSystem.settings.editorInputBehaviorInPlayMode = _savedEditorInput;
    }

    private IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    private IEnumerator Tap(Key key)
    {
        _keys.Add(key);
        yield return Frames(3);
        _keys.Remove(key);
        yield return Frames(3);
    }

    private IEnumerator ClickMouse(bool right = false)
    {
        if (right) _rmb = true; else _lmb = true;
        yield return Frames(3);
        if (right) _rmb = false; else _lmb = false;
        yield return Frames(3);
    }

    private void ReleaseAll()
    {
        _keys.Clear();
        _lmb = _rmb = false;
    }

    // ================================================================== player state (read only)

    private static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static object Get(object o, string field)
    {
        for (Type t = o.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo f = t.GetField(field, Any);
            if (f != null) return f.GetValue(o);
        }
        return null;
    }
    private static T Get<T>(object o, string field) where T : class => Get(o, field) as T;

    private GrabbableObject Held => Get<GrabbableObject>(_pc, "grabbedObject");
    private GameObject Equipped => Get<GameObject>(_pc, "_equippedObject");
    private SnapZoneNew ActiveZone => Get<SnapZoneNew>(_pc, "_activeSnapZoneNew");
    private float GrabDist => (float)Get(_pc, "grabPointCameraDist");
    private float GrabRange => (float)Get(_pc, "grabRange");
    private bool CanMove => (bool)Get(_pc, "_canMove");
    private float Pitch => (float)Get(_pc, "_xRot");
    private string ActionMap => _pc.PlayerInput.currentActionMap?.name ?? "";
    private bool InPoi => ActionMap == "Planar Interaction";
    private Vector3 Feet => _cc.bounds.center - Vector3.up * _cc.bounds.extents.y;
    private Vector3 Eye => _cam.position;
    private float EyeHeight => Eye.y - Feet.y;

    // ================================================================== logging

    private void Note(string line) => Log.AppendLine($"{Seconds,7:0.0}s  {line}");
    private void Detail(string line) => Log.AppendLine($"           {line}");

    private void Finding(string line)
    {
        string f = $"[{_stepName}] {line}";
        if (Findings.Contains(f)) return;
        Findings.Add(f);
        Log.AppendLine($"           !! {line}");
    }

    private void OnLog(string condition, string stackTrace, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        string first = condition.Split('\n')[0];
        string key = $"[{_stepName}] {type}: {first}";
        if (_errorCounts.TryGetValue(key, out int n)) { _errorCounts[key] = n + 1; return; }
        _errorCounts[key] = 1;
        string where = stackTrace.Split('\n').FirstOrDefault(l => l.Contains("Assets/")) ?? stackTrace.Split('\n').FirstOrDefault() ?? "";
        Errors.Add($"{key}  @ {where.Trim()}");
        Log.AppendLine($"           ERR {type}: {first}  @ {where.Trim()}");
    }

    private void CountContinue() => _continuePresses++;

    // ================================================================== main loop

    private IEnumerator Start()
    {
        _t0 = Time.realtimeSinceStartup;
        Application.logMessageReceived += OnLog;
        // A lab's last Continue can load the next lab (Extraction loads HPLC); stay alive and end the run there.
        DontDestroyOnLoad(gameObject);
        _labScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;
        if (Pass == 1)
        {
            string shots = $"Logs/PlaytestShots/{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}";
            if (System.IO.Directory.Exists(shots)) System.IO.Directory.Delete(shots, true);
        }
        Log.AppendLine($"Playtest pass {Pass} ({(Pass == 1 ? "careful: E to carry, surprise on" : "clumsy: mouse-hold carry, detours, surprise off")}), " +
                       $"{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}, {DateTime.Now}");

        float wait = 0f;
        int startFrames = 0;
        while ((PlayerController.Instance == null || SceneSequenceManager.Current == null) && (wait < 20f || startFrames < 300))
        {
            wait += Time.unscaledDeltaTime;
            startFrames++;
            yield return null;
        }
        _pc = PlayerController.Instance;
        _seq = SceneSequenceManager.Current;
        if (_pc == null || _seq == null)
        {
            Finish(_pc == null ? "no PC player in the scene" : "no SceneSequenceManager");
            yield break;
        }
        _cc = _pc.GetComponent<CharacterController>();
        _cam = _pc.GetComponentInChildren<Camera>(true).transform;
        SetupInput();
        UIEvents.FloatingPanelContinueButtonPressed.AddListener(CountContinue);
        // Let the player land before reading the floor height.
        for (float t = 0f; t < 3f && !_cc.isGrounded; t += Time.unscaledDeltaTime) yield return null;
        _floorY = Feet.y;
        float ground = GroundUnder(Eye);
        if (!float.IsNaN(ground))
        {
            if (Mathf.Abs(ground - _floorY) > 0.1f) Detail($"(the player's capsule bottom is at {_floorY:0.00} but the floor under them is at {ground:0.00})");
            _floorY = ground;
        }

        if (StudyManager.Instance != null)
            StudyManager.Instance.Override = Pass == 1 ? StudyManager.SurpriseOverride.AlwaysOn : StudyManager.SurpriseOverride.AlwaysOff;

        // Wait for the sequence to begin (it waits 1 s, then lets the player move).
        wait = 0f;
        // Count frames too: a lab that streams in the garden can stall one frame for 30 s.
        int frames = 0;
        while (_seq.CurrentStep == null && (wait < 15f || frames < 300)) { wait += Time.unscaledDeltaTime; frames++; yield return null; }
        if (_seq.CurrentStep == null) { Finish("sequence never started"); yield break; }
        yield return Frames(5);
        PairDevices();

        // Does input reach the player? Turn a little and see. (Skipped when the first step already opened a close-up,
        // e.g. the player starts inside the walk-up trigger; close-up steps check their own input.)
        if (!CanMove || InPoi) Detail($"skipping the input check: the lab opened with can move {CanMove}, close-up {InPoi}");
        else {
        float yaw0 = _pc.transform.eulerAngles.y;
        _delta += new Vector2(30f, 0f);
        yield return Frames(4);
        float turned = Mathf.Abs(Mathf.DeltaAngle(yaw0, _pc.transform.eulerAngles.y));
        if (turned < 0.5f && (InPoi || !CanMove))
            Detail($"input check cut short: the first step opened a close-up (can move {CanMove}, map {ActionMap})");
        else if (turned < 0.5f)
        {
            Finding($"virtual mouse did not turn the player (can move: {CanMove}, map: {ActionMap}); input not delivered");
            Finish("input not delivered");
            yield break;
        }
        Note($"input ok (turned {turned:0.0} deg)");
        }
        Note($"player at {Feet}, eye height {EyeHeight:0.00} m, grab range {GrabRange:0.0} m");

        if (Pass == 2) yield return Wander();

        SequenceStep last = null;
        float labStart = Time.realtimeSinceStartup;
        _seqFinished = false;
        SceneSequenceManager.SequenceFinished += OnSeqFinished;
        void OnSeqFinished() => _seqFinished = true;

        while (!_seqFinished)
        {
            if (Time.realtimeSinceStartup - labStart > LabTimeout) { Finish("lab timed out"); yield break; }
            SequenceStep step = _seq.CurrentStep;
            if (step == null) { yield return null; continue; }
            if (step == last)
            {
                // Still the same step: it is waiting on a Continue button, or a forced completion is in progress.
                if (step.Complete && !WaitingAuto(step)) yield return PressContinue(step);
                yield return null;
                continue;
            }
            if (last is PlanarInteractionStep && !InPoi)
                yield return WaitFor(() => CanMove || InPoi, 3f);
            last = step;
            _stepName = step.name;
            Note($"STEP {step.name} [{step.GetType().Name}]  \"{Short(step.SequenceInstruction)}\"");
            yield return RunStep(step);
            if (_seq.CurrentStep == step && step.Complete && !WaitingAuto(step))
                yield return PressContinue(step);
            if (IsLastStep(step) && step.Complete) { yield return Frames(30); if (!_seqFinished && _seq.CurrentStep == step) _seqFinished = true; }
        }
        SceneSequenceManager.SequenceFinished -= OnSeqFinished;
        ReleaseAll();
        yield return CheckEndState();
        Finish("sequence finished");
    }

    private bool IsLastStep(SequenceStep s) => _seq.Steps.Count > 0 && _seq.Steps[_seq.Steps.Count - 1] == s;

    private static bool WaitingAuto(SequenceStep s)
    {
        object ct = Get(s, "completeType");
        return ct != null && (SequenceStep.CompleteType)ct == SequenceStep.CompleteType.WaitAndAutoComplete;
    }

    private static string Short(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("\n", " ");
        return s.Length > 90 ? s.Substring(0, 87) + "..." : s;
    }

    // ------------------------------------------------------------------ flying objects

    private Rigidbody[] _bodies = new Rigidbody[0];
    private float _nextBodyScan;
    private PlanarObjectInteractor _poiCache;
    private readonly HashSet<string> _flyReported = new();
    private const float FlySpeed = 4f; // m/s: nothing set down or dropped in a lab should move this fast

    /// <summary>
    /// Flags a loose rigidbody (not in the player's hand) that suddenly moves fast: something knocked flying by a
    /// held part, pushed out of an overlap after a snap, or thrown on release.
    /// </summary>
    private void FixedUpdate()
    {
        if (_cc == null) return;
        if (Time.unscaledTime > _nextBodyScan)
        {
            _bodies = FindObjectsByType<Rigidbody>(FindObjectsSortMode.None);
            if (_poiCache == null) _poiCache = FindAnyObjectByType<PlanarObjectInteractor>();
            _nextBodyScan = Time.unscaledTime + 2f;
        }
        GrabbableObject held = Held;
        GameObject poiHeld = _poiCache != null ? Get<GameObject>(_poiCache, "grabbedObject") : null;
        foreach (Rigidbody rb in _bodies)
        {
            if (rb == null || rb.isKinematic || !rb.gameObject.activeInHierarchy) continue;
            if (rb.transform.IsChildOf(_pc.transform)) continue;
            if (held != null && rb.gameObject == held.gameObject) continue;
            if (poiHeld != null && rb.gameObject == poiHeld) continue;
            // Falling is fine; flying is sideways or upward.
            Vector3 vel = rb.linearVelocity;
            float side = new Vector2(vel.x, vel.z).magnitude;
            if (side < 3f && vel.y < 2f) continue;
            float v = vel.magnitude;
            string key = $"{_stepName}|{rb.name}";
            if (!_flyReported.Add(key)) continue;
            string near = "";
            Collider[] hits = Physics.OverlapSphere(rb.worldCenterOfMass, 0.25f, ~0, QueryTriggerInteraction.Ignore)
                .Where(c => c.attachedRigidbody != rb && !c.transform.IsChildOf(_pc.transform)).Take(3).ToArray();
            if (hits.Length > 0) near = $"; touching {string.Join(", ", hits.Select(Path))}";
            string carrying = held != null ? $"; player holds {held.name}" : poiHeld != null ? $"; close-up holds {poiHeld.name}" : "";
            string kind = rb.GetComponent<GrabbableObject>() != null ? "" : " (not a grabbable)";
            Finding($"{rb.name}{kind} flew off at {v:0.0} m/s (sideways {side:0.0}, up {vel.y:0.0}) from {rb.position}{near}{carrying}");
        }
    }

    private void Update()
    {
        if (_cc == null) return;
        if (Time.unscaledDeltaTime > 0.25f && Seconds > 5f)
        {
            _hitches++;
            if (_hitches <= 5) Detail($"(frame hitch {Time.unscaledDeltaTime * 1000f:0} ms)");
        }
        if (Feet.y < _floorY - 3f)
        {
            Finding($"player fell below the floor (y {Feet.y:0.0})");
            _cc.enabled = false;
            _pc.transform.position += Vector3.up * (_floorY - Feet.y + 0.2f);
            _cc.enabled = true;
        }
    }

    private void Finish(string why)
    {
        if (Done) return;
        ReleaseAll();
        EndReason = why;
        Done = true;
        Log.AppendLine($"END: {why} after {Seconds:0.0}s; steps by player {StepsByPlayer}, automatic {StepsAuto}, forced {StepsForced}; " +
                       $"{Findings.Count} findings, {Errors.Count} distinct errors, {_hitches} frame hitches over 250 ms");
        foreach (var kv in _errorCounts.Where(kv => kv.Value > 1)) Log.AppendLine($"  (x{kv.Value}) {kv.Key}");
        Finished?.Invoke(this);
    }

    // ================================================================== per step

    private IEnumerator RunStep(SequenceStep step)
    {
        float t0 = Time.realtimeSinceStartup;
        bool Timeout() => Time.realtimeSinceStartup - t0 > StepTimeout;

        IEnumerator act = step switch
        {
            SurpriseEventStep => WatchSurprise(step),
            WaitAndAutoCompleteStep => null,
            TriggerEnterStep t => DoTrigger(t),
            SnapObjectToZoneStep s => DoSnapStep(s),
            MultiSnapObjectToZoneStep m => DoMultiSnap(m),
            GrabObjectStep g => DoGrabStep(g),
            PlanarInteractionStep p => DoPoi(p),
            QuestionStep q => DoQuestion(q),
            MttProcessStep mp => DoMttProcess(mp),
            _ => DoByEvents(step),
        };

        if (Pass == 2) yield return Clumsy(step);

        bool shot = false;
        void MaybeShoot()
        {
            if (shot || Pass != 1 || Time.realtimeSinceStartup - t0 < 1.5f) return;
            shot = true;
            Shoot(step.name + "_a");
        }

        if (act != null)
        {
            // Run the action, but stop as soon as the step completes or time runs out.
            var runner = new Runner(this, act);
            while (!runner.Done && !step.Complete && _seq.CurrentStep == step && !Timeout()) { MaybeShoot(); yield return null; }
            runner.Stop();
            _keys.Clear(); // A snap can finish the step before Tap releases E.
            if (Held == null && !InPoi) _lmb = _rmb = false;
            yield return Frames(2);
        }
        if (Pass == 1 && (step.Complete || _seq.CurrentStep != step)) Shoot(step.name + "_b");

        // Steps that finish by themselves (timers, machines).
        while (!step.Complete && _seq.CurrentStep == step && !Timeout()) yield return null;

        if (_seq.CurrentStep != step || step.Complete)
        {
            if (act == null || step is SurpriseEventStep) StepsAuto++; else StepsByPlayer++;
            Detail($"done in {Time.realtimeSinceStartup - t0:0.0}s");
            var fitted = step.GetComponent<PoiAlignedSnap>();
            if (fitted != null) StartCoroutine(CheckFitStays(fitted, step.name));
            yield break;
        }

        Finding($"STUCK: the player could not finish this step in {StepTimeout:0} s; forcing it");
        StepsForced++;
        ReleaseAll();
        if (Held != null) { _lmb = false; yield return Frames(3); }
        if (InPoi && step is PlanarInteractionStep pis) pis.CompleteStepAndEndPOI();
        else step.CompleteStep();
        yield return Frames(10);
        if (InPoi && _seq.CurrentStep is not PlanarInteractionStep)
        {
            var poi = FindAnyObjectByType<PlanarObjectInteractor>();
            if (poi != null) { poi.EndPOI(); Detail("ended the close-up by hand"); }
        }
        yield return WaitFor(() => CanMove || InPoi, 3f);
    }

    /// <summary>
    /// Renders what the player sees (world-space instruction card included) to Logs/PlaytestShots/&lt;scene&gt;/, so the
    /// card's place and the close-up framing can be checked after a run.
    /// </summary>
    private void Shoot(string name)
    {
        try
        {
            Camera cam = Camera.allCameras.Where(c => c.enabled && c.targetTexture == null).OrderByDescending(c => c.depth)
                .FirstOrDefault() ?? Camera.main;
            if (cam == null) return;
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            string dir = $"Logs/PlaytestShots/{scene}";
            System.IO.Directory.CreateDirectory(dir);
            var rt = RenderTexture.GetTemporary(960, 540, 24);
            RenderTexture prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            tex.Apply();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            System.IO.File.WriteAllBytes($"{dir}/{_shotIndex++:00}_{name}.png", tex.EncodeToPNG());
            // The caption is a screen overlay, which camera renders leave out: log what it shows, and grab the real
            // screen for the first few views.
            GameObject caption = GameObject.Find("InstructionCaption");
            if (caption != null)
            {
                var ct = caption.GetComponentInChildren<TMPro.TextMeshProUGUI>();
                Detail($"(caption {(caption.activeInHierarchy ? "shown" : "hidden")}: \"{(ct != null ? ct.text.Replace("\n", " | ") : "")}\")");
            }
            if (_shotIndex <= 8) ScreenCapture.CaptureScreenshot($"{dir}/{_shotIndex - 1:00}_{name}_screen.png");
            var tp = FindAnyObjectByType<TextPanel>();
            if (!TextPanel.CaptionOnScreen && tp != null && tp.Panel != null && tp.Panel.activeInHierarchy)
            {
                Vector3 vp = cam.WorldToViewportPoint(tp.Panel.transform.position);
                Detail($"(card at {tp.Panel.transform.position}, {Vector3.Distance(cam.transform.position, tp.Panel.transform.position):0.0} m away, " +
                       $"viewport {vp.x:0.00},{vp.y:0.00}{(vp.z < 0 ? " behind" : "")}, scale {tp.Panel.transform.lossyScale.x:0.000})");
            }
            Destroy(tex);
        }
        catch (Exception e) { Detail($"(screenshot failed: {e.Message})"); }
    }
    private int _shotIndex;

    /// <summary>Runs a nested coroutine and lets the caller stop it.</summary>
    private class Runner
    {
        private readonly PlaytestDriver _d;
        private readonly Coroutine _co;
        public bool Done;
        public Runner(PlaytestDriver d, IEnumerator e) { _d = d; _co = d.StartCoroutine(Wrap(e)); }
        private IEnumerator Wrap(IEnumerator e) { yield return e; Done = true; }
        public void Stop() { if (!Done && _co != null) _d.StopCoroutine(_co); Done = true; }
    }

    private IEnumerator WaitFor(Func<bool> cond, float seconds)
    {
        float t = 0f;
        while (!cond() && t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
    }

    // ================================================================== looking

    /// <summary>Turns the view toward a world point with mouse movement. Returns when on target or after timeout.</summary>
    private IEnumerator LookAt(Vector3 p, float tol = 0.5f, float timeout = 3f, float degPerSec = 240f)
    {
        float t = 0f;
        while (t < timeout)
        {
            if (!CanMove || InPoi) yield break;
            Vector3 d = p - Eye;
            if (d.sqrMagnitude < 1e-6f) yield break;
            float wantYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float wantPitch = -Mathf.Asin(Mathf.Clamp(d.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            float yawErr = Mathf.DeltaAngle(_pc.transform.eulerAngles.y, wantYaw);
            float pitchErr = Mathf.Clamp(wantPitch, -89f, 89f) - Pitch;
            if (Mathf.Abs(yawErr) < tol && Mathf.Abs(pitchErr) < tol) yield break;
            float step = degPerSec * Mathf.Max(Time.unscaledDeltaTime, 0.005f);
            float dy = Mathf.Clamp(yawErr, -step, step), dp = Mathf.Clamp(pitchErr, -step, step);
            _delta += new Vector2(dy * 100f / _pc.LookSensitivityHorizontal, -dp * 100f / _pc.LookSensitivityVertical);
            t += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    private bool CenterRay(out RaycastHit hit, int mask, bool triggers = false) =>
        Physics.Raycast(Eye, _cam.forward, out hit, Mathf.Infinity, mask,
            triggers ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore);

    private static int ClickMask => LayerMask.GetMask("Default", "UI", "Menu");
    private static int GrabMask => LayerMask.GetMask("Default");

    /// <summary>Points on a collider worth aiming at (centre first, then the face toward the eye, then spread out).</summary>
    private IEnumerable<Vector3> AimPoints(Collider col, Vector3 eye)
    {
        Bounds b = col.bounds;
        yield return b.center;
        Vector3 cp = col.ClosestPoint(eye);
        yield return Vector3.Lerp(cp, b.center, 0.3f);
        yield return b.center + Vector3.up * b.extents.y * 0.6f;
        for (int i = 0; i < 10; i++)
        {
            var r = new Vector3((float)_rng.NextDouble() * 2 - 1, (float)_rng.NextDouble() * 2 - 1, (float)_rng.NextDouble() * 2 - 1) * 0.7f;
            Vector3 p = b.center + Vector3.Scale(r, b.extents);
            yield return col.ClosestPoint(p);
        }
    }

    /// <summary>A point on col that a ray from eye reaches first (with accept deciding what counts as hitting it).</summary>
    private bool VisiblePoint(Collider col, Vector3 eye, int mask, Func<RaycastHit, bool> accept, float range, out Vector3 point)
    {
        foreach (Vector3 p in AimPoints(col, eye))
        {
            Vector3 d = p - eye;
            if (d.magnitude > range) continue;
            // Aim a hair past the surface point so the ray lands on it.
            if (Physics.Raycast(eye, d.normalized, out RaycastHit hit, d.magnitude + 0.05f, mask, QueryTriggerInteraction.Ignore) &&
                (accept(hit) || accept(PlayerController.ClickThroughShell(new Ray(eye, d.normalized), hit, mask))))
            {
                point = p;
                return true;
            }
        }
        point = default;
        return false;
    }

    // ================================================================== walking

    private float Radius => _cc.radius * Mathf.Max(_pc.transform.lossyScale.x, _pc.transform.lossyScale.z);
    private float Height => _cc.height * _pc.transform.lossyScale.y;
    private readonly Dictionary<Vector2Int, bool> _free = new();
    private const float Cell = 0.3f;

    private bool IsFree(Vector3 feet)
    {
        float r = Radius * 1.05f;
        Vector3 a = feet + Vector3.up * (r + 0.12f), b = feet + Vector3.up * Mathf.Max(Height - r, r + 0.13f);
        foreach (Collider c in Physics.OverlapCapsule(a, b, r, ~0, QueryTriggerInteraction.Ignore))
        {
            if (c.transform.IsChildOf(_pc.transform)) continue;
            if (Held != null && c.transform.IsChildOf(Held.transform)) continue;
            return false;
        }
        // Something to stand on.
        return Physics.Raycast(feet + Vector3.up * 0.5f, Vector3.down, 1.2f, ~0, QueryTriggerInteraction.Ignore);
    }

    private Vector2Int CellOf(Vector3 p) => new(Mathf.RoundToInt(p.x / Cell), Mathf.RoundToInt(p.z / Cell));
    private Vector3 PosOf(Vector2Int c) => new(c.x * Cell, _floorY, c.y * Cell);

    private bool FreeCell(Vector2Int c)
    {
        if (!_free.TryGetValue(c, out bool f)) _free[c] = f = IsFree(PosOf(c));
        return f;
    }

    private Vector2Int NearestFree(Vector2Int c, int maxRing = 6)
    {
        if (FreeCell(c)) return c;
        for (int ring = 1; ring <= maxRing; ring++)
            for (int dx = -ring; dx <= ring; dx++)
                for (int dz = -ring; dz <= ring; dz++)
                {
                    if (Mathf.Abs(dx) != ring && Mathf.Abs(dz) != ring) continue;
                    var n = new Vector2Int(c.x + dx, c.y + dz);
                    if (FreeCell(n)) return n;
                }
        return new Vector2Int(int.MinValue, 0);
    }

    /// <summary>A* over floor cells. Null when there is no path.</summary>
    private List<Vector3> Plan(Vector3 from, Vector3 to)
    {
        _free.Clear(); // furniture and parts may have moved since the last plan
        Vector2Int s = NearestFree(CellOf(from), 3), g = NearestFree(CellOf(to), 4);
        if (s.x == int.MinValue || g.x == int.MinValue) return null;
        var open = new SortedSet<(float f, int id)>();
        var cells = new List<Vector2Int>();
        var index = new Dictionary<Vector2Int, int>();
        var gScore = new List<float>();
        var parent = new List<int>();
        int Add(Vector2Int c, float gs, int p) { index[c] = cells.Count; cells.Add(c); gScore.Add(gs); parent.Add(p); return cells.Count - 1; }
        float H(Vector2Int c) => Vector2.Distance(c, g);
        int start = Add(s, 0, -1);
        open.Add((H(s), start));
        var closed = new HashSet<int>();
        int found = -1, expansions = 0;
        while (open.Count > 0 && expansions < 30000)
        {
            var cur = open.Min;
            open.Remove(cur);
            int id = cur.id;
            if (closed.Contains(id)) continue;
            closed.Add(id);
            expansions++;
            if (cells[id] == g) { found = id; break; }
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0) continue;
                    var n = new Vector2Int(cells[id].x + dx, cells[id].y + dz);
                    if (!FreeCell(n)) continue;
                    if (dx != 0 && dz != 0 && (!FreeCell(new Vector2Int(cells[id].x + dx, cells[id].y)) || !FreeCell(new Vector2Int(cells[id].x, cells[id].y + dz)))) continue;
                    float ng = gScore[id] + ((dx != 0 && dz != 0) ? 1.414f : 1f);
                    if (index.TryGetValue(n, out int nid))
                    {
                        if (closed.Contains(nid) || ng >= gScore[nid]) continue;
                        gScore[nid] = ng;
                        parent[nid] = id;
                        open.Add((ng + H(n), nid));
                    }
                    else
                    {
                        nid = Add(n, ng, id);
                        open.Add((ng + H(n), nid));
                    }
                }
        }
        if (found < 0) return null;
        var path = new List<Vector3>();
        for (int id = found; id >= 0; id = parent[id]) path.Add(PosOf(cells[id]));
        path.Reverse();
        // String-pull: drop waypoints that can be walked past in a straight line.
        var smooth = new List<Vector3> { from };
        int i0 = 0;
        while (i0 < path.Count - 1)
        {
            int best = i0 + 1;
            for (int j = path.Count - 1; j > i0 + 1; j--)
                if (Clear(smooth[^1], path[j])) { best = j; break; }
            smooth.Add(path[best]);
            i0 = best;
        }
        if (Vector3.Distance(smooth[^1], to) > 0.05f && IsFree(new Vector3(to.x, _floorY, to.z)) && Clear(smooth[^1], to)) smooth.Add(new Vector3(to.x, _floorY, to.z));
        return smooth;
    }

    private bool Clear(Vector3 a, Vector3 b)
    {
        float d = Vector3.Distance(a, b);
        for (float t = 0f; t <= d; t += 0.15f)
            if (!IsFree(Vector3.Lerp(a, b, t / Mathf.Max(d, 0.001f)))) return false;
        return true;
    }

    /// <summary>Walks to a floor point with W and mouse turns. False when there is no way there or the player gets stuck.</summary>
    private IEnumerator WalkTo(Vector3 goal, Action<bool> result, float arrive = 0.25f)
    {
        bool ok = false;
        RefreshFloor();
        goal.y = _floorY;
        for (int attempt = 0; attempt < 3 && !ok; attempt++)
        {
            List<Vector3> path = Plan(Feet, goal);
            if (path == null)
            {
                // The grid planner found no way round; walk straight at it like a person would and see.
                Detail($"no planned path to {goal}; heading straight for it");
                path = new List<Vector3> { Feet, goal };
            }
            if (attempt == 0) Detail($"walking {path.Count - 1} legs from {Feet} to {goal} (floor {_floorY:0.00}, can move {CanMove})");
            bool stuck = false;
            for (int i = 1; i < path.Count && !stuck; i++)
            {
                Vector3 wp = path[i];
                float lastDist = float.MaxValue, stall = 0f, t = 0f;
                while (true)
                {
                    Vector3 flat = wp - Feet; flat.y = 0f;
                    float dist = flat.magnitude;
                    if (dist < (i == path.Count - 1 ? arrive : 0.35f)) break;
                    if (!CanMove || InPoi) { _keys.Remove(Key.W); Detail($"stopped walking: can move {CanMove}, close-up {InPoi}"); result(false); yield break; }
                    float wantYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                    float yawErr = Mathf.DeltaAngle(_pc.transform.eulerAngles.y, wantYaw);
                    float step = 300f * Time.unscaledDeltaTime;
                    float pitchErr = 12f - Pitch; // look slightly down while walking, like a person
                    _delta += new Vector2(Mathf.Clamp(yawErr, -step, step) * 100f / _pc.LookSensitivityHorizontal,
                        -Mathf.Clamp(pitchErr, -step, step) * 100f / _pc.LookSensitivityVertical);
                    // Slow down near the goal: tap W so the last few centimetres don't overshoot.
                    bool near = dist < 0.6f;
                    if (Mathf.Abs(yawErr) < 35f && (!near || Time.frameCount % 2 == 0)) _keys.Add(Key.W); else _keys.Remove(Key.W);
                    if (dist < lastDist - 0.01f) { lastDist = dist; stall = 0f; } else stall += Time.unscaledDeltaTime;
                    t += Time.unscaledDeltaTime;
                    if (stall > 1.5f || t > 25f) { stuck = true; break; }
                    yield return null;
                }
            }
            _keys.Remove(Key.W);
            if (!stuck)
            {
                Vector3 off = goal - Feet; off.y = 0f;
                ok = off.magnitude < 0.7f;
            }
            else
            {
                Detail($"walk stalled near {Feet}; backing up and replanning");
                _keys.Add(Key.S);
                yield return Frames(15);
                _keys.Remove(Key.S);
            }
        }
        result(ok);
    }

    /// <summary>
    /// Walks to somewhere the target can be seen and reached from. visible(eye) says whether the target is usable from an
    /// eye position; reach is the furthest the eye may be from the target's centre.
    /// </summary>
    /// <summary>The floor height read at startup can be off while the player is still settling; use where they stand now.</summary>
    private void RefreshFloor()
    {
        float y = GroundUnder(Eye);
        if (!float.IsNaN(y) && Mathf.Abs(y - _floorY) > 0.05f) { _floorY = y; _free.Clear(); }
    }

    /// <summary>Height of the first solid surface below a point, ignoring the player; NaN if none within 6 m.</summary>
    private float GroundUnder(Vector3 from)
    {
        float best = float.NaN, bestDist = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(_pc.transform) || h.collider == _cc) continue;
            if (Held != null && h.collider.transform.IsChildOf(Held.transform)) continue;
            if (h.distance < bestDist) { bestDist = h.distance; best = h.point.y; }
        }
        return best;
    }

    private IEnumerator Approach(Bounds target, Func<Vector3, bool> visible, float reach, Action<bool> result, float minDist = 0.6f)
    {
        RefreshFloor();
        if (Vector3.Distance(Eye, target.center) <= reach && visible(Eye)) { result(true); yield break; }

        var candidates = new List<Vector3>();
        Vector3 c = target.center;
        float baseR = Mathf.Max(new Vector2(target.extents.x, target.extents.z).magnitude, 0.2f);
        for (float r = baseR + minDist; r <= reach + baseR; r += 0.35f)
            for (int a = 0; a < 24; a++)
            {
                float ang = a * 15f * Mathf.Deg2Rad;
                candidates.Add(new Vector3(c.x + Mathf.Sin(ang) * r, _floorY, c.z + Mathf.Cos(ang) * r));
            }
        Vector3 me = Feet;
        float eyeH = EyeHeight;
        var ordered = candidates
            .Where(p => Vector3.Distance(p + Vector3.up * eyeH, c) <= reach && IsFree(p) && visible(p + Vector3.up * eyeH))
            .OrderBy(p => Vector3.Distance(p, me) + 0.4f * Vector3.Distance(p, new Vector3(c.x, _floorY, c.z)))
            .Take(6).ToList();
        if (ordered.Count == 0)
        {
            Detail($"no spot found to reach {Fmt(target.center)} from (reach {reach:0.0} m)");
            result(false);
            yield break;
        }
        foreach (Vector3 spot in ordered)
        {
            yield return WalkTo(spot, _ => { });
            // Being near a waypoint does not guarantee a clear ray to a small part.
            if (Vector3.Distance(Eye, c) <= reach && visible(Eye)) { result(true); yield break; }
        }
        result(Vector3.Distance(Eye, c) <= reach && visible(Eye));
    }

    private static string Fmt(Vector3 v) => $"({v.x:0.00}, {v.y:0.00}, {v.z:0.00})";

    // ================================================================== basic actions

    /// <summary>Walks up to a collider, looks at it and clicks it the way PlayerController.UIClick does.</summary>
    private IEnumerator ClickCollider(Collider col, Action<bool> result, bool right = false)
    {
        if (col == null || !col.gameObject.activeInHierarchy || !col.enabled) { result(false); yield break; }
        // A hit on a part nested in the target (a lid on the plate) counts when the click is handed up to the target.
        StepClickTarget want = col.GetComponent<StepClickTarget>();
        bool Same(Collider c) => c == col || (want != null && c != null && c.TryGetComponent(out StepClickTarget t) &&
                                              t.ActiveForCurrentStep() == want);
        bool Accept(RaycastHit h) => Same(h.collider);
        float reach = 30f; // UIClick has no range limit, but a person walks up to what they click
        reach = Mathf.Min(reach, Mathf.Max(GrabRange, 3.5f));
        bool ok = false;
        yield return Approach(col.bounds, eye => VisiblePoint(col, eye, ClickMask, Accept, reach, out _), reach, r => ok = r);
        if (!ok)
        {
            // Say what is in the way, seen from where the player stands.
            Vector3 d = col.bounds.center - Eye;
            string blocker = "nothing";
            foreach (RaycastHit bh in Physics.RaycastAll(Eye, d.normalized, d.magnitude + 0.5f, ClickMask, QueryTriggerInteraction.Ignore)
                         .OrderBy(bh => bh.distance))
            {
                if (bh.collider.transform.IsChildOf(_pc.transform)) continue;
                blocker = Path(bh.collider);
                break;
            }
            Detail($"could not get a clear view of {Path(col)} to click it (from here the ray hits {blocker})");
            result(false);
            yield break;
        }
        if (!VisiblePoint(col, Eye, ClickMask, Accept, reach + 1f, out Vector3 p)) { result(false); yield break; }
        yield return LookAt(p);
        bool OnTarget(out RaycastHit h)
        {
            if (!CenterRay(out h, ClickMask)) return false;
            h = PlayerController.ClickThroughShell(new Ray(_cam.position, _cam.forward), h, ClickMask);
            return Same(h.collider);
        }
        if (!OnTarget(out RaycastHit hit))
        {
            // Settle a little more and try once more.
            yield return LookAt(p, 0.15f, 1.5f, 60f);
            if (!OnTarget(out hit))
            {
                Detail($"aimed at {Path(col)} but the centre ray hits {(hit.collider ? Path(hit.collider) : "nothing")}");
                result(false);
                yield break;
            }
        }
        yield return ClickMouse(right);
        if (_clickLogs++ < 400) Detail($"clicked {Path(col)} from {Vector3.Distance(Eye, p):0.0} m");
        result(true);
    }

    private static string Path(Component c)
    {
        if (c == null) return "null";
        Transform t = c.transform;
        return t.parent != null ? $"{t.parent.name}/{t.name}" : t.name;
    }

    private IEnumerable<Collider> GrabColliders(GrabbableObject g) =>
        g.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy);

    private bool GrabRayHits(RaycastHit h, GrabbableObject g) => h.transform != null && h.transform.GetComponent<GrabbableObject>() == g;

    /// <summary>Looks at a part and picks it up: E (equip) or the left button held (grab).</summary>
    private IEnumerator PickUp(GrabbableObject g, bool equip, Action<bool> result)
    {
        if (g == null) { result(false); yield break; }
        if (equip ? Equipped == g.gameObject : Held == g) { result(true); yield break; }
        yield return DropWhatever();
        float reach = GrabRange - 0.25f;
        Collider[] cols = GrabColliders(g).ToArray();
        if (cols.Length == 0) { Finding($"{g.name} has no enabled collider, so it can't be picked up"); result(false); yield break; }
        bool Visible(Vector3 eye) => cols.Any(c => VisiblePoint(c, eye, GrabMask, h => GrabRayHits(h, g), reach, out _));
        bool ok = false;
        Bounds b = cols[0].bounds;
        foreach (Collider c in cols) b.Encapsulate(c.bounds);
        yield return Approach(b, Visible, reach, r => ok = r);
        if (!ok)
        {
            // Shut in a cabinet or fridge: open the door that is in the way, as a person would, and try again.
            bool opened = false;
            yield return OpenWhatBlocks(b, c => c.transform.IsChildOf(g.transform), reach, r => opened = r);
            if (opened) yield return Approach(b, Visible, reach, r => ok = r);
        }
        if (!ok) { Detail($"could not get within reach of {g.name}"); result(false); yield break; }
        Collider col = cols.FirstOrDefault(c => VisiblePoint(c, Eye, GrabMask, h => GrabRayHits(h, g), reach, out _));
        if (col == null) { result(false); yield break; }
        VisiblePoint(col, Eye, GrabMask, h => GrabRayHits(h, g), reach, out Vector3 p);
        yield return LookAt(p);
        yield return LookAt(p, 0.2f, 1f, 60f);
        if (equip)
        {
            yield return Tap(Key.E);
            yield return Frames(2);
            ok = Equipped == g.gameObject;
        }
        else
        {
            _lmb = true;
            yield return Frames(4);
            ok = Held == g;
            if (!ok) { _lmb = false; yield return Frames(2); }
        }
        Detail(ok ? $"{(equip ? "equipped (E)" : "grabbed (mouse held)")} {g.name}" :
            $"tried to {(equip ? "equip" : "grab")} {g.name} but nothing happened (canGrab {g.canGrab}, canEquip {g.canEquip}, centre ray hits " +
            $"{(CenterRay(out RaycastHit hh, GrabMask) ? Path(hh.collider) : "nothing")})");
        result(ok);
    }

    private static bool IsClickable(Collider c) => c != null && c.enabled && c.gameObject.activeInHierarchy &&
        (c.GetComponent<IClickable>() != null || c.GetComponent<UnityEngine.UI.Button>() != null || c.GetComponent<UnityEngine.UI.Toggle>() != null);

    /// <summary>
    /// Looks at the target from spots around it; if the first thing in the way is a clickable part (a cabinet or fridge
    /// door) or sits on a part with a clickable piece, clicks that once and waits for it to open.
    /// </summary>
    private IEnumerator OpenWhatBlocks(Bounds target, Func<Collider, bool> isTarget, float reach, Action<bool> result)
    {
        var counts = new Dictionary<Collider, int>();
        Vector3 c = target.center;
        float eyeH = EyeHeight;
        for (float r = 0.8f; r <= reach; r += 0.5f)
            for (int a = 0; a < 24; a++)
            {
                float ang = a * 15f * Mathf.Deg2Rad;
                var feet = new Vector3(c.x + Mathf.Sin(ang) * r, _floorY, c.z + Mathf.Cos(ang) * r);
                if (!IsFree(feet)) continue;
                Vector3 eye = feet + Vector3.up * eyeH;
                Vector3 d = c - eye;
                foreach (RaycastHit h in Physics.RaycastAll(eye, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore)
                             .OrderBy(h => h.distance))
                {
                    if (h.collider.transform.IsChildOf(_pc.transform) || h.collider == _cc) continue;
                    if (isTarget(h.collider)) break;
                    Collider door = IsClickable(h.collider) ? h.collider
                        : h.collider.transform.parent != null
                            ? h.collider.transform.parent.GetComponentsInChildren<Collider>().FirstOrDefault(IsClickable) : null;
                    if (door != null) counts[door] = counts.TryGetValue(door, out int n) ? n + 1 : 1;
                    break;
                }
            }
        if (counts.Count == 0) { result(false); yield break; }
        Collider best = counts.OrderByDescending(kv => kv.Value).First().Key;
        Detail($"{Path(best)} is in the way and can be clicked; clicking it to open it");
        bool ok = false;
        yield return ClickCollider(best, r => ok = r);
        yield return Frames(100);
        result(ok);
    }

    /// <summary>Lets go of whatever is in hand, on the bench in front if it was equipped.</summary>
    private IEnumerator DropWhatever()
    {
        if (Held != null)
        {
            _lmb = false;
            yield return Frames(4);
        }
        if (Equipped != null)
        {
            // Put it down on a surface in front.
            yield return LookAt(Eye + Vector3.ProjectOnPlane(_cam.forward, Vector3.up).normalized * 1.2f + Vector3.down * 1.2f, 2f, 1f);
            yield return Tap(Key.E);
            yield return Frames(3);
        }
    }

    // ================================================================== carrying

    private Bounds TriggerBounds(Component zone)
    {
        Collider c = zone.GetComponents<Collider>().FirstOrDefault(x => x.isTrigger) ?? zone.GetComponentInChildren<Collider>();
        return c != null ? c.bounds : new Bounds(zone.transform.position, Vector3.one * 0.1f);
    }

    /// <summary>E-carry: aim at the zone until its ghost shows, then press E.</summary>
    private IEnumerator EquipIntoZone(SnapZoneNew zone, Action<bool> result)
    {
        Bounds zb = TriggerBounds(zone);
        float reach = GrabRange - 0.3f;
        bool ok = false;
        yield return Approach(zb, eye => true, reach, r => ok = r);
        Collider zc = zone.GetComponents<Collider>().FirstOrDefault(x => x.isTrigger) ?? zone.GetComponentInChildren<Collider>();
        var aims = zc != null ? new[] { zb.center, zc.ClosestPoint(Eye), zb.center + Vector3.up * zb.extents.y * 0.5f } : new[] { zb.center };
        foreach (Vector3 p in aims)
        {
            yield return LookAt(p);
            yield return Frames(3);
            if (ActiveZone == zone) break;
        }
        if (ActiveZone != zone)
        {
            Detail($"looked at {zone.name} but no snap ghost appeared (zone active {zone.SnapZoneActive})");
            result(false);
            yield break;
        }
        GameObject carried = Equipped;
        yield return Tap(Key.E);
        yield return Frames(3);
        ok = zone.SnappedObject != null && carried != null && zone.SnappedObject.gameObject == carried;
        Detail(ok ? $"pressed E on {zone.name}: snapped" : $"pressed E on {zone.name} but it did not snap");
        result(ok);
    }

    /// <summary>
    /// Mouse-hold carry: keeps the left button down and steers the held part with view direction and scroll until the
    /// collider `part` overlaps `target`, then lets go if release is set.
    /// </summary>
    private IEnumerator HoldInto(GrabbableObject g, Collider part, Bounds target, bool release, Func<bool> done, Action<bool> result)
    {
        if (Held != g) { result(false); yield break; }
        float reach = Mathf.Min(GrabRange, 4.5f);
        bool ok = false;
        yield return Approach(target, eye => Vector3.Distance(eye, target.center) > 1.0f, reach, r => ok = r, 1.0f);
        if (Held != g) { Detail($"{g.name} slipped out of the hand on the way"); result(false); yield break; }

        float t = 0f;
        bool inside = false;
        while (t < 8f)
        {
            if (Held != g) break;
            // Where must the pivot be for the part's collider centre to sit at the target centre?
            Vector3 offset = (part != null ? part.bounds.center : g.transform.position) - g.transform.position;
            Vector3 pivotGoal = target.center - offset;
            Vector3 d = pivotGoal - Eye;
            float wantDist = Mathf.Clamp(d.magnitude, 0.55f, 4.9f);
            yield return LookAt(pivotGoal, 0.3f, 0.05f, 180f);
            float diff = wantDist - GrabDist;
            _scroll = Mathf.Clamp(diff / (20f * Mathf.Max(Time.unscaledDeltaTime, 0.005f)), -3f, 3f);
            inside = part != null ? part.bounds.Intersects(target) && target.Contains(part.bounds.center) || (done != null && done())
                : target.Contains(g.transform.position);
            if (done != null && done()) { inside = true; break; }
            if (inside && Mathf.Abs(diff) < 0.03f) break;
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!inside)
            Detail($"could not steer {g.name} into {Fmt(target.center)} (held part at {Fmt(part != null ? part.bounds.center : g.transform.position)})");
        if (release && Held == g)
        {
            _lmb = false;
            yield return Frames(6);
        }
        result(inside);
    }

    // ================================================================== step handlers

    private bool PreferEquip(GrabbableObject g) => g.canEquip && (Pass == 1 || !g.canGrab);

    private IEnumerator DoSnapStep(SnapObjectToZoneStep step)
    {
        var obj = Get<GameObject>(step, "objectToSnap");
        var zone = Get<SnapZoneNew>(step, "zoneToSnapTo");
        if (obj == null || zone == null) { Finding("snap step has no object or zone set"); yield break; }
        var g = obj.GetComponent<GrabbableObject>();
        yield return SnapInto(g, zone);
    }

    private IEnumerator SnapInto(GrabbableObject g, SnapZoneNew zone)
    {
        if (g == null) { Finding($"the part for {zone.name} has no GrabbableObject"); yield break; }
        if (zone.SnappedObject == g) yield break;
        if (!g.gameObject.activeInHierarchy) { Finding($"{g.name} is inactive, so it can't be picked up"); yield break; }
        if (!g.canGrab && !g.canEquip) Finding($"{g.name} can be neither grabbed nor equipped at the start of the step");

        for (int attempt = 0; attempt < 3 && zone.SnappedObject != g; attempt++)
        {
            bool equip = attempt == 1 ? !PreferEquip(g) : PreferEquip(g);
            if (equip && !g.canEquip) equip = false;
            if (!equip && !g.canGrab) equip = true;
            bool ok = false;
            if (equip ? Equipped != g.gameObject : Held != g) yield return PickUp(g, equip, r => ok = r);
            else ok = true;
            if (!ok) continue;
            if (equip) yield return EquipIntoZone(zone, r => ok = r);
            else
            {
                Collider part = GrabColliders(g).FirstOrDefault();
                yield return HoldInto(g, part, TriggerBounds(zone), false, () => zone.SnappedObject == g, r => ok = r);
                if (!ok && Held == g && zone.SnappedObject != g)
                {
                    // Walls in the way (a part going into a flask or a rack): hold it over the zone and drop it in,
                    // as a person would.
                    Bounds above = TriggerBounds(zone);
                    above.center += Vector3.up * (above.extents.y + 0.18f);
                    Detail($"holding {g.name} over {zone.name} to drop it in");
                    yield return HoldInto(g, part, above, false, () => zone.SnappedObject == g, r => { });
                }
                if (Held == g) { _lmb = false; yield return Frames(6); }
                yield return WaitFor(() => zone.SnappedObject == g, 2.5f);
                if (zone.SnappedObject != g) Detail($"let go of {g.name} over {zone.name} but it did not snap");
            }
            if (zone.SnappedObject != g) yield return DropWhatever();
        }
    }

    private IEnumerator DoMultiSnap(MultiSnapObjectToZoneStep step)
    {
        foreach (SnapZonePair pair in step.snaps)
        {
            if (pair.snapZone.SnappedObject != null && pair.snapZone.SnappedObject.gameObject == pair.objectToSnap) continue;
            yield return SnapInto(pair.objectToSnap.GetComponent<GrabbableObject>(), pair.snapZone);
        }
    }

    private IEnumerator DoGrabStep(GrabObjectStep step)
    {
        var obj = Get<GameObject>(step, "_objectToGrab");
        bool allowEquip = (bool)Get(step, "allowEquip");
        var g = obj != null ? obj.GetComponent<GrabbableObject>() : null;
        if (g == null) { Finding("grab step has no grabbable object"); yield break; }
        bool equip = allowEquip && g.canEquip && (Pass == 1 || !g.canGrab);
        if (!equip && !g.canGrab) Finding($"{g.name} can't be grabbed and the step doesn't accept equipping");
        bool ok = false;
        for (int attempt = 0; attempt < 3 && !ok; attempt++)
            yield return PickUp(g, equip, r => ok = r);
    }

    private IEnumerator DoTrigger(TriggerEnterStep step)
    {
        var required = Get<List<Collider>>(step, "collidersToPutInTrigger") ?? new List<Collider>();
        Collider trig = step.GetComponent<Collider>();
        if (trig == null) { Finding("trigger step has no collider"); yield break; }
        if (required.Count == 0) Detail("trigger step lists nothing that has to enter it");
        foreach (Collider c in required)
        {
            if (c == null) { Finding("trigger step lists an empty collider"); continue; }
            if (c.transform.IsChildOf(_pc.transform) || c == _cc)
            {
                // Walk in: aim for the middle of the trigger's footprint.
                Bounds b = trig.bounds;
                Vector3 goal = new(b.center.x, _floorY, b.center.z);
                bool ok = false;
                yield return WalkTo(goal, r => ok = r, 0.2f);
                if (!ok) Detail("could not walk into the trigger area");
                // Look at the arrow target like a player would.
                var data = Get(step, "arrowPointerData");
                var at = data != null ? Get<GameObject>(data, "pointAtObject") : null;
                if (at != null) yield return LookAt(at.transform.position, 1f, 1.2f);
                continue;
            }
            GrabbableObject g = c.GetComponentInParent<GrabbableObject>();
            if (g == null) { Finding($"{Path(c)} must enter the trigger but nothing carries it"); continue; }
            for (int attempt = 0; attempt < 3 && !step.Complete; attempt++)
            {
                bool ok = false;
                if (g.canGrab)
                {
                    if (Held != g) yield return PickUp(g, false, r => ok = r);
                    if (Held != g) continue;
                    yield return HoldInto(g, c, trig.bounds, false, () => step.Complete, r => ok = r);
                    yield return WaitFor(() => step.Complete, 1f);
                }
                else if (g.canEquip)
                {
                    Finding($"{g.name} can only be equipped, and an equipped part is hidden, so it can't touch the trigger until dropped");
                    yield return PickUp(g, true, r => ok = r);
                    if (!ok) continue;
                    yield return Approach(trig.bounds, eye => true, GrabRange - 0.3f, r => ok = r);
                    yield return LookAt(trig.bounds.center + Vector3.down * trig.bounds.extents.y);
                    yield return Tap(Key.E);
                    yield return WaitFor(() => step.Complete, 1.5f);
                }
                else Finding($"{g.name} can't be picked up to put it in the trigger");
            }
            // Put the tool down again once the step is done, the way a person would before the next step.
        }
    }

    private IEnumerator WatchSurprise(SequenceStep step)
    {
        var target = Get<SurpriseAnimation>(step, "surprise");
        if (target != null) yield return LookAt(target.transform.position, 1f, 1.5f);
    }

    // ------------------------------------------------------------------ events: who completes this step?

    private class Lead
    {
        public string kind;           // click, snap, fill, button, auto
        public Component source;      // the clickable / zone / button
        public string how;
        public int depth;
    }

    private static readonly HashSet<string> CompleteMethods = new() { "CompleteStep", "CompleteStepAndEndPOI" };

    private static IEnumerable<(UnityEngine.Object target, string method)> Calls(UnityEventBase e)
    {
        for (int i = 0; i < e.GetPersistentEventCount(); i++)
            yield return (e.GetPersistentTarget(i), e.GetPersistentMethodName(i));
        object callList = Get(e, "m_Calls");
        if (callList == null) yield break;
        foreach (string listName in new[] { "m_RuntimeCalls", "m_ExecutingCalls" })
        {
            if (Get(callList, listName) is not System.Collections.IList list) continue;
            foreach (object call in list)
            {
                if (call == null) continue;
                Delegate del = null;
                for (Type t = call.GetType(); t != null && del == null; t = t.BaseType)
                    foreach (FieldInfo f in t.GetFields(Any))
                        if (typeof(Delegate).IsAssignableFrom(f.FieldType)) { del = f.GetValue(call) as Delegate; if (del != null) break; }
                if (del?.Target is UnityEngine.Object uo) yield return (uo, del.Method.Name);
            }
            break;
        }
    }

    /// <summary>Every UnityEvent on every behaviour in the scene, with the object holding it (a StepClickTarget binding...).</summary>
    private static List<(MonoBehaviour owner, object holder, UnityEventBase evt)> AllEvents()
    {
        var found = new List<(MonoBehaviour, object, UnityEventBase)>();
        foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            Collect(mb, mb, found, 0);
        }
        return found;
    }

    private static void Collect(MonoBehaviour owner, object o, List<(MonoBehaviour, object, UnityEventBase)> found, int depth)
    {
        if (o == null || depth > 3) return;
        for (Type t = o.GetType(); t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
            foreach (FieldInfo f in t.GetFields(Any | BindingFlags.DeclaredOnly))
            {
                Type ft = f.FieldType;
                if (typeof(UnityEventBase).IsAssignableFrom(ft))
                {
                    if (f.GetValue(o) is UnityEventBase e) found.Add((owner, o, e));
                }
                else if (ft.IsArray || (ft.IsGenericType && ft.GetGenericTypeDefinition() == typeof(List<>)))
                {
                    Type el = ft.IsArray ? ft.GetElementType() : ft.GetGenericArguments()[0];
                    if (el == null || el.IsPrimitive || typeof(UnityEngine.Object).IsAssignableFrom(el) || el == typeof(string)) continue;
                    if (f.GetValue(o) is System.Collections.IEnumerable items)
                        foreach (object item in items)
                        {
                            if (item is UnityEventBase ie) found.Add((owner, o, ie));
                            else if (item != null && !(item is UnityEngine.Object)) Collect(owner, item, found, depth + 1);
                        }
                }
                else if (!ft.IsPrimitive && !ft.IsEnum && ft != typeof(string) && !typeof(UnityEngine.Object).IsAssignableFrom(ft) &&
                         ft.IsClass && ft.IsSerializable && ft.Namespace == null)
                {
                    Collect(owner, f.GetValue(o), found, depth + 1);
                }
            }
    }

    /// <summary>Works backwards from the step's CompleteStep to something a player can do.</summary>
    private List<Lead> FindLeads(SequenceStep step)
    {
        var events = AllEvents();
        var leads = new List<Lead>();
        var frontier = new HashSet<UnityEngine.Object> { step };
        var seen = new HashSet<UnityEngine.Object>();
        for (int depth = 0; depth < 4 && frontier.Count > 0; depth++)
        {
            var next = new HashSet<UnityEngine.Object>();
            foreach (var (owner, holder, evt) in events)
            {
                bool hits = Calls(evt).Any(c => c.target != null && frontier.Contains(c.target) &&
                                                (depth > 0 || CompleteMethods.Contains(c.method)));
                if (!hits) continue;
                // A step's own start/complete events run by themselves.
                if (owner is SequenceStep) continue;
                if (owner is StepClickTarget && holder is StepClickTarget.Binding binding)
                {
                    if (binding.step == step)
                        leads.Add(new Lead { kind = "click", source = owner, how = $"StepClickTarget binding on {Path(owner)}", depth = depth });
                    continue;
                }
                switch (owner)
                {
                    case ComputerSetup setup:
                        leads.Add(new Lead { kind = "setup", source = setup, how = "click the flashing fields" });
                        continue;
                    case BasicTravelPoint point:
                        leads.Add(new Lead { kind = "walk", source = point, how = $"walk to {Path(point)}" });
                        continue;
                    case UnityEngine.UI.Button b:
                        leads.Add(new Lead { kind = "button", source = b, how = $"button {Path(b)}", depth = depth });
                        continue;
                    case UnityEngine.UI.Toggle tg:
                        leads.Add(new Lead { kind = "button", source = tg, how = $"toggle {Path(tg)}", depth = depth });
                        continue;
                    case SnapZoneNew z:
                        leads.Add(new Lead { kind = "snap", source = z, how = $"snap into {Path(z)}", depth = depth });
                        continue;
                    case FillCollider fc:
                        leads.Add(new Lead { kind = "fill", source = fc, how = $"fill {Path(fc)}", depth = depth });
                        continue;
                }
                if (owner is IClickable)
                {
                    leads.Add(new Lead { kind = "click", source = owner, how = $"{owner.GetType().Name} on {Path(owner)}", depth = depth });
                    continue;
                }
                if (seen.Add(owner)) next.Add(owner);
                if (seen.Add(owner.gameObject)) next.Add(owner.gameObject);
            }
            frontier = next;
        }
        return leads.OrderBy(l => l.depth).ThenBy(l => l.kind == "click" ? 0 : l.kind == "button" ? 1 : 2).ToList();
    }

    private IEnumerator DoByEvents(SequenceStep step)
    {
        List<Lead> leads = FindLeads(step);
        if (leads.Count == 0)
        {
            Detail("no click, button or zone leads to this step's completion; waiting");
            yield break;
        }
        Detail("leads: " + string.Join("; ", leads.Take(4).Select(l => l.how)));
        foreach (Lead lead in leads)
        {
            if (step.Complete || _seq.CurrentStep != step) yield break;
            switch (lead.kind)
            {
                case "setup":
                    foreach (var button in ((ComputerSetup)lead.source).buttonsToClick)
                        if (button != null) yield return ClickCollider(button.GetComponent<Collider>(), _ => { });
                    break;
                case "walk":
                    Vector3 goal = lead.source.transform.position;
                    yield return WalkTo(new Vector3(goal.x, _floorY, goal.z), _ => { }, 0.2f);
                    break;
                case "click":
                case "button":
                {
                    Collider col = lead.source.GetComponent<Collider>();
                    if (col == null || !col.enabled)
                    {
                        // A clickable whose collider is off is usually waiting for an animation; give it a moment.
                        yield return WaitFor(() => col != null && col.enabled, 20f);
                        if (col == null || !col.enabled)
                        {
                            if (col == null) Finding($"{lead.how} has no collider, so it can't be clicked on PC");
                            else Detail($"{Path(col)} stayed unclickable (collider off) for 20 s");
                            continue;
                        }
                    }
                    // Keep clicking every few seconds, as a person would when nothing seems to happen (some clicks only
                    // count once something has happened, e.g. the first Korotkoff tap).
                    int fails = 0;
                    for (int attempt = 0; attempt < 30 && !step.Complete && _seq.CurrentStep == step && fails < 3; attempt++)
                    {
                        bool ok = false;
                        if (attempt == 3) Detail("(still clicking every 2.5 s...)");
                        if (InPoi) yield return ScreenClick(col, true, r => ok = r);
                        else yield return ClickCollider(col, r => ok = r);
                        if (!ok) fails++;
                        yield return WaitFor(() => step.Complete || _seq.CurrentStep != step, 2.5f);
                        if (attempt == 1 && !step.Complete && _seq.CurrentStep == step)
                            Detail($"clicked {Path(col)} twice and the step did not complete");
                    }
                    break;
                }
                case "snap":
                {
                    var z = (SnapZoneNew)lead.source;
                    GrabbableObject g = z.snappableGrabbables?.FirstOrDefault(x => x != null && x.gameObject.activeInHierarchy);
                    if (g != null) yield return SnapInto(g, z);
                    break;
                }
                default:
                    Detail($"lead '{lead.how}' is not something the playtester can do yet");
                    break;
            }
            yield return WaitFor(() => step.Complete || _seq.CurrentStep != step, 2f);
        }
    }

    // ------------------------------------------------------------------ Continue button

    private bool _seqFinished;

    private IEnumerator PressContinue(SequenceStep step)
    {
        if (_seqFinished) yield break; // the last step: the lab is over, nothing to continue
        var panel = FindAnyObjectByType<TextPanel>();
        var buttonObj = panel != null ? Get<GameObject>(panel, "continueButtonObj") : null;
        yield return WaitFor(() => buttonObj != null && buttonObj.activeInHierarchy, 2f);
        if (buttonObj == null || !buttonObj.activeInHierarchy)
        {
            if (_seq.CurrentStep == step && !_seqFinished) Finding("step is complete and waiting for Continue, but no Continue button is showing");
            yield return Frames(30);
            if (_seq.CurrentStep == step && !_seqFinished) { UIEvents.FloatingPanelContinueButtonPressed.Invoke(); Detail("pressed Continue by hand"); }
            yield break;
        }
        int before = _continuePresses;
        if (TextPanel.CaptionOnScreen)
        {
            // The instructions are a caption at the bottom of the screen; Continue is the Enter key.
            yield return Tap(Key.Enter);
            yield return Frames(3);
            if (_continuePresses == before && _seq.CurrentStep == step && !_seqFinished)
            {
                Finding("pressing Enter did not continue");
                UIEvents.FloatingPanelContinueButtonPressed.Invoke();
            }
            else Detail("pressed Continue (Enter)");
            yield break;
        }
        Collider col = buttonObj.GetComponent<Collider>();
        bool ok = false;
        if (InPoi) yield return ScreenClick(col, true, r => ok = r);
        else yield return ClickCollider(col, r => ok = r);
        yield return Frames(3);
        if (_continuePresses == before && _seq.CurrentStep == step)
        {
            if (InPoi)
            {
                yield return ScreenClick(col, false, r => ok = r);
                yield return Frames(3);
            }
            if (_continuePresses == before && _seq.CurrentStep == step)
            {
                Finding("could not press the Continue button" + (InPoi ? " in the close-up view" : ""));
                UIEvents.FloatingPanelContinueButtonPressed.Invoke();
            }
        }
        else Detail("pressed Continue");
    }

    // ------------------------------------------------------------------ questions

    private IEnumerator DoQuestion(QuestionStep step)
    {
        var panel = FindAnyObjectByType<TextPanel>();
        if (panel == null) { Finding("question step but no TextPanel"); yield break; }
        yield return Frames(10);
        var options = Get<System.Collections.IList>(panel, "options");
        var check = Get<GameObject>(panel, "checkAnswerButton");
        int answer = (int)Get(step, "answerIndex");
        bool free = (bool)Get(step, "freeFormAnswer");
        var order = new List<int>();
        if (Pass == 2 && !free) order.Add((answer + 1) % 4);
        order.Add(free ? 0 : answer);
        foreach (int i in order)
        {
            if (step.Complete) break;
            var button = Get<UnityEngine.UI.Button>(options[i], "button");
            bool ok = false;
            yield return ClickCollider(button != null ? button.GetComponent<Collider>() : null, r => ok = r);
            if (!ok) { Finding($"could not click answer {i} of the question"); continue; }
            yield return ClickCollider(check != null ? check.GetComponent<Collider>() : null, r => ok = r);
            if (!ok) Finding("could not click the question's Check button");
            yield return Frames(20);
        }
    }

    // ------------------------------------------------------------------ MTT machine steps

    private IEnumerator DoMttProcess(MttProcessStep step)
    {
        if (step.completion == MttProcessStep.Completion.WaitForPreviousRun || step.startAutomatically) yield break;
        var button = step.machine != null ? step.machine.runButton : null;
        if (button == null) { Finding("machine step has no Run button"); yield break; }
        Collider col = button.GetComponent<Collider>();
        if (col == null) { Finding($"Run button {Path(button)} has no collider"); yield break; }
        bool ok = false;
        yield return ClickCollider(col, r => ok = r);
    }

    // ------------------------------------------------------------------ close-ups (POI)

    private IEnumerator MouseTo(Vector2 target, float seconds = 0.4f)
    {
        Vector2 start = _mousePos;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            _mousePos = Vector2.Lerp(start, target, Mathf.SmoothStep(0f, 1f, t / seconds));
            yield return null;
        }
        _mousePos = target;
        yield return null;
    }

    private Vector2 ToScreen(Vector3 world)
    {
        Camera cam = Camera.main;
        Vector3 s = cam.WorldToScreenPoint(world);
        return new Vector2(s.x, s.y);
    }

    /// <summary>Clicks a collider with the cursor (close-up views): right button is the close-up's click.</summary>
    private IEnumerator ScreenClick(Collider col, bool right, Action<bool> result)
    {
        if (col == null) { result(false); yield break; }
        Camera cam = Camera.main;
        Vector3 sp = cam.WorldToScreenPoint(col.bounds.center);
        if (sp.z < 0f || sp.x < 0 || sp.y < 0 || sp.x > UnityEngine.Screen.width || sp.y > UnityEngine.Screen.height)
        {
            Detail($"{Path(col)} is off screen in the close-up view");
            result(false);
            yield break;
        }
        yield return MouseTo(sp);
        yield return ClickMouse(right);
        Detail($"{(right ? "right" : "left")}-clicked {Path(col)} with the cursor");
        result(true);
    }

    private IEnumerator DoPoi(PlanarInteractionStep step)
    {
        // Wait for the camera to settle in the close-up.
        yield return WaitFor(() => InPoi, 3f);
        if (!InPoi && (bool)Get(step, "beginPOI")) Finding("close-up step started but the view did not switch to the close-up");
        var poi = Get<PlanarObjectInteractor>(step, "objectInteractor");
        if (poi != null && poi.POICam != null) yield return new WaitForSeconds(poi.POICam.moveDuration);
        yield return Frames(2);

        var fit = step.GetComponent<PoiAlignedSnap>();
        if (fit != null) CheckPoiView(Get<SnapZoneNew>(fit, "zone"), Get<GrabbableObject>(fit, "part"));
        var type = (PlanarInteractionStep.InteractorType)Get(step, "interactorType");
        if (fit != null) { yield return PoiFit(step, fit, poi); yield break; }
        if (type == PlanarInteractionStep.InteractorType.Pipette) { yield return PoiPipette(step, poi); yield break; }
        if (type == PlanarInteractionStep.InteractorType.Fill) { yield return PoiFill(step, poi); yield break; }
        Detail("close-up step with a custom task; trying its event leads");
        yield return DoByEvents(step);
    }

    /// <summary>
    /// Can the player see where the part goes from the close-up camera, and the part itself? Logs what is in the way
    /// (another prop between the camera and the holder) and whether the target is off screen.
    /// </summary>
    private void CheckPoiView(SnapZoneNew zone, GrabbableObject part)
    {
        Camera cam = Camera.allCameras.Where(c => c.enabled && c.targetTexture == null).OrderByDescending(c => c.depth).FirstOrDefault();
        if (cam == null || zone == null) return;
        Transform target = zone.snapPoint != null ? zone.snapPoint : zone.transform;
        foreach ((string what, Vector3 p, Transform own) in new[] { ("the snap point", target.position, zone.transform),
                     ("the part", part != null ? part.transform.position : target.position, part != null ? part.transform : zone.transform) })
        {
            Vector3 vp = cam.WorldToViewportPoint(p);
            if (vp.z <= 0f || vp.x < 0.03f || vp.x > 0.97f || vp.y < 0.03f || vp.y > 0.97f)
            {
                Finding($"close-up: {what} is off screen (viewport {vp.x:0.00}, {vp.y:0.00})");
                continue;
            }
            Vector3 from = cam.transform.position;
            foreach (RaycastHit h in Physics.RaycastAll(from, (p - from).normalized, Vector3.Distance(from, p) - 0.03f, GrabMask, QueryTriggerInteraction.Ignore)
                         .OrderBy(h => h.distance))
            {
                Transform t = h.collider.transform;
                if (t.IsChildOf(own) || (part != null && t.IsChildOf(part.transform)) || t.IsChildOf(zone.transform.root) && t.GetComponentInParent<SnapZoneNew>() == zone) continue;
                if (target.IsChildOf(t) || (zone.transform.parent != null && t == zone.transform.parent)) continue;
                if (Vector3.Distance(h.point, p) < 0.25f) continue; // the holder or bench the point sits in
                Finding($"close-up: {Path(h.collider)} blocks the view of {what}");
                break;
            }
        }
    }

    private GameObject PoiHeld(PlanarObjectInteractor poi) => poi != null ? Get<GameObject>(poi, "grabbedObject") : null;

    private IEnumerator PoiGrab(PlanarObjectInteractor poi, GrabbableObject part, Action<bool> result)
    {
        Collider col = GrabColliders(part).FirstOrDefault();
        if (col == null) { Finding($"{part.name} has no collider to drag in the close-up"); result(false); yield break; }
        for (int attempt = 0; attempt < 3; attempt++)
        {
            Vector3 aim = attempt == 0 ? col.bounds.center : col.ClosestPoint(Camera.main.transform.position);
            yield return MouseTo(ToScreen(aim));
            _lmb = true;
            yield return Frames(4);
            if (PoiHeld(poi) == part.gameObject) { Detail($"picked up {part.name} in the close-up"); result(true); yield break; }
            _lmb = false;
            yield return Frames(3);
        }
        Ray ray = Camera.main.ScreenPointToRay(_mousePos);
        string hitName = Physics.Raycast(ray, out RaycastHit hit, 5f, GrabMask, QueryTriggerInteraction.Ignore) ? Path(hit.collider) : "nothing within 5 m";
        Finding($"could not pick up {part.name} in the close-up (canGrab {part.canGrab}; cursor ray hits {hitName})");
        result(false);
    }

    private IEnumerator PoiFit(PlanarInteractionStep step, PoiAlignedSnap fit, PlanarObjectInteractor poi)
    {
        var part = Get<GrabbableObject>(fit, "part");
        var zone = Get<SnapZoneNew>(fit, "zone");
        for (int attempt = 0; attempt < 3 && !step.Complete; attempt++)
        {
            bool ok = false;
            yield return PoiGrab(poi, part, r => ok = r);
            if (!ok) yield break;
            Vector3 goal = zone.snapPoint != null ? zone.snapPoint.position : zone.transform.position;
            Vector3 offset = GrabColliders(part).First().bounds.center - part.transform.position;
            yield return MouseTo(ToScreen(goal + offset), 0.8f);
            // Turn it with Q/E until it lines up.
            Key turn = Key.E;
            float best = AngleOff(fit, part, zone), since = 0f;
            for (float t = 0f; t < 8f && !fit.IsAligned; t += Time.unscaledDeltaTime)
            {
                _keys.Add(turn);
                yield return null;
                since += Time.unscaledDeltaTime;
                float a = AngleOff(fit, part, zone);
                if (a < best - 0.5f) { best = a; since = 0f; }
                else if (since > 0.6f) { _keys.Remove(turn); turn = turn == Key.E ? Key.Q : Key.E; since = 0f; best = a; }
                _mousePos = ToScreen(goal + offset);
            }
            _keys.Remove(Key.E);
            _keys.Remove(Key.Q);
            yield return Frames(4);
            if (!fit.IsAligned) Detail($"could not turn {part.name} into line (still {AngleOff(fit, part, zone):0} deg off)");
            // Turning moved the part about where the cursor holds it: steer by what is seen, as a person would,
            // until the part itself sits over the snap point on screen.
            for (int k = 0; k < 25 && !Get<GrabbableObject>(zone, "snapCandidate"); k++)
            {
                Vector2 err = ToScreen(goal) - ToScreen(part.transform.position);
                if (err.magnitude < 2f) break;
                _mousePos += err * 0.8f;
                yield return Frames(3);
            }
            // Nudge around the goal until the ghost shows, then let go.
            Vector2 settled = _mousePos;
            for (int k = 0; k < 8 && !Get<GrabbableObject>(zone, "snapCandidate"); k++)
            {
                _mousePos = settled + new Vector2(Mathf.Cos(k) * 6f * k, Mathf.Sin(k) * 6f * k);
                yield return Frames(4);
            }
            Vector3 relLocal = zone.snapPoint.InverseTransformPoint(part.transform.position);
            string at = $"part {relLocal.x:0.00},{relLocal.y:0.00},{relLocal.z:0.00} from the snap point (snap-point space), {AngleOff(fit, part, zone):0} deg off, aligned {fit.IsAligned}, zone open {zone.SnapZoneActive}, candidate {(Get<GrabbableObject>(zone, "snapCandidate") != null)}";
            _lmb = false;
            yield return WaitFor(() => step.Complete, 2.5f);
            if (!step.Complete) Detail($"let go of {part.name} but it did not snap; at release: {at}");
        }
    }

    /// <summary>After a close-up fit, the part must still be on its snap point once the close-up has ended.</summary>
    private IEnumerator CheckFitStays(PoiAlignedSnap fit, string stepName)
    {
        var part = Get<GrabbableObject>(fit, "part");
        var zone = Get<SnapZoneNew>(fit, "zone");
        if (part == null || zone == null || zone.snapPoint == null) yield break;
        for (float t = 0f; t < 3f && InPoi; t += Time.unscaledDeltaTime) yield return null;
        for (int i = 0; i < 45; i++) yield return null;
        var poi = Get<PlanarObjectInteractor>(fit.GetComponent<PlanarInteractionStep>(), "objectInteractor");
        if (poi != null && Get<List<Collider>>(poi, "collidersToDisableOnGrab")?.Any(c => c != null && !c.enabled) == true)
            Finding("a collider stayed disabled after the close-up");
        var pour = part.GetComponent<PourAction>();
        var rest = pour != null ? Get<Transform>(pour, "setDownPose") : null;
        if (rest != null) yield return WaitFor(() => !part.inSnapPosition, 4f);
        float off = Vector3.Distance(part.transform.position, rest != null && !part.inSnapPosition ? rest.position : zone.snapPoint.position);
        if (off > 0.03f)
        {
            string line = $"{part.name} was away from its expected position after the close-up ended ({off:0.00} m away, at {part.transform.position})";
            Findings.Add($"[{stepName}] {line}");
            Log.AppendLine($"           !! ({stepName}) {line}");
        }
        else Detail($"{part.name} reached its expected position after the close-up ({off * 100f:0.0} cm)");
    }

    private static float AngleOff(PoiAlignedSnap fit, GrabbableObject part, SnapZoneNew zone)
    {
        var up = (Vector3)Get(fit, "partLocalUp");
        return Vector3.Angle(part.transform.TransformDirection(up), zone.snapPoint.TransformDirection(up));
    }

    private IEnumerator PoiPipette(PlanarInteractionStep step, PlanarObjectInteractor poi)
    {
        var zone = Get<PipetteZone>(step, "stepPipetteZone");
        var config = Get<PipetteConfig>(step, "stepPipetteConfig");
        GameObject pip = config?.AuthorizedPipette;
        var g = pip != null ? pip.GetComponentInParent<GrabbableObject>() : null;
        if (zone == null || g == null) { Finding("pipette step has no zone or pipette"); yield break; }
        for (int attempt = 0; attempt < 3 && !step.Complete; attempt++)
        {
            bool ok = PoiHeld(poi) == g.gameObject;
            if (!ok) yield return PoiGrab(poi, g, r => ok = r);
            if (!ok) yield break;
            Collider zc = zone.GetComponent<Collider>();
            Vector3 tipOffset = pip.GetComponent<Collider>() != null ? pip.GetComponent<Collider>().bounds.center - g.transform.position : Vector3.zero;
            Vector3 goal = (zc != null ? zc.bounds.center : zone.transform.position) - tipOffset;
            yield return MouseTo(ToScreen(goal), 0.8f);
            for (int k = 0; k < 12 && !zone.ZoneActive; k++)
            {
                _mousePos = ToScreen(goal) + new Vector2(0f, (k % 2 == 0 ? 1 : -1) * 5f * k);
                yield return Frames(5);
            }
            if (!zone.ZoneActive) { Detail($"could not get the pipette tip into {zone.name}"); }
            _keys.Add(Key.F);
            yield return WaitFor(() => step.Complete, 6f);
            _keys.Remove(Key.F);
            yield return Frames(3);
            if (!step.Complete) Detail($"held F over {zone.name} but nothing was pipetted (zone active {zone.ZoneActive}, usable {zone.ZoneUsable})");
        }
        _lmb = false;
        yield return Frames(4);
    }

    private IEnumerator PoiFill(PlanarInteractionStep step, PlanarObjectInteractor poi)
    {
        var fill = Get<FillCollider>(step, "fillCollider");
        if (fill == null || fill.allowedSource == null) { Finding("fill step has no fill collider or pour source"); yield break; }
        var g = fill.allowedSource.GetComponentInParent<GrabbableObject>();
        if (g == null) { Detail("fill source is not something to pick up; trying event leads"); yield return DoByEvents(step); yield break; }
        bool filled = false;
        void OnFilled(FillCollider f) { if (f == fill) filled = true; }
        PlayerEvents.PlayerFilledCollider.AddListener(OnFilled);
        for (int attempt = 0; attempt < 2 && !filled && !step.Complete; attempt++)
        {
            bool ok = PoiHeld(poi) == g.gameObject;
            if (!ok) yield return PoiGrab(poi, g, r => ok = r);
            if (!ok) break;
            Bounds fb = fill.GetComponent<Collider>() != null ? fill.GetComponent<Collider>().bounds : new Bounds(fill.transform.position, Vector3.one * 0.05f);
            var spout = fill.allowedSource.transform;
            Vector3 above = fb.center + Vector3.up * (fb.extents.y + Vector3.Distance(spout.position, g.transform.position) + 0.1f);
            yield return MouseTo(ToScreen(above), 0.8f);
            Key tilt = attempt == 0 ? Key.E : Key.Q;
            _keys.Add(tilt);
            yield return WaitFor(() => filled || g.transform.up.y < -0.96f, 4f);
            _keys.Remove(tilt);
            yield return Frames(3);
            // Aim the bottle opening over the target, leaving space for the stream.
            above = fb.center + Vector3.up * (fb.extents.y + 0.1f) - (spout.position - g.transform.position);
            yield return MouseTo(ToScreen(above), 0.4f);
            yield return WaitFor(() => filled || step.Complete, 10f);
            if (!filled) Detail($"tilted the {g.name} over {fill.name} with {tilt} but it did not fill (level {fill.liquidVolume?.level:0.00}, spout offset {Fmt(spout.position - fb.center)}, emitting {fill.allowedSource.isEmitting})");
        }
        _lmb = false;
        PlayerEvents.PlayerFilledCollider.RemoveListener(OnFilled);
        yield return WaitFor(() => step.Complete, 3f);
    }

    // ================================================================== clumsy player (pass 2)

    private IEnumerator Wander()
    {
        Note("wander: walks off to look around before starting");
        Vector3 start = Feet;
        Vector3 away = start + new Vector3((float)_rng.NextDouble() * 6f - 3f, 0f, (float)_rng.NextDouble() * 6f - 3f);
        bool ok = false;
        yield return WalkTo(away, r => ok = r, 0.5f);
        for (int i = 0; i < 4; i++) yield return LookAt(Eye + Quaternion.Euler(0, 90 * i, 0) * Vector3.forward * 3f, 2f, 1f);
    }

    private IEnumerator Clumsy(SequenceStep step)
    {
        // Click a later step's control before its turn: nothing should happen.
        if (!_clickAheadOnce && step is CompleteOnFunctionStep)
        {
            var later = _seq.Steps.SkipWhile(s => s != step).Skip(2).Take(4).ToList();
            var ahead = FindObjectsByType<StepClickTarget>(FindObjectsSortMode.None)
                .FirstOrDefault(c => c.bindings.All(b => b.step != step) && c.bindings.Any(b => later.Contains(b.step)) && c.GetComponent<Collider>());
            if (ahead != null)
            {
                _clickAheadOnce = true;
                Note($"clumsy: clicks {ahead.name}, which belongs to a later step");
                int idx = _seq.Steps.ToList().IndexOf(step);
                bool ok = false;
                yield return ClickCollider(ahead.GetComponent<Collider>(), r => ok = r);
                yield return Frames(10);
                if (_seq.CurrentStep != step || later.Any(s => s.Complete || s.Initialized))
                    Finding($"clicking {ahead.name} early changed the sequence");
            }
        }

        // Pick up something that isn't needed, then put it back down.
        if (!_wrongGrabOnce && (step is SnapObjectToZoneStep || step is GrabObjectStep))
        {
            var needed = new HashSet<GrabbableObject>(step.SequenceGrabbableObjects.Where(x => x != null));
            var other = FindObjectsByType<GrabbableObject>(FindObjectsSortMode.None)
                .Where(x => x.canGrab && !needed.Contains(x) && x.gameObject.activeInHierarchy && !x.inSnapPosition &&
                            Vector3.Distance(x.transform.position, Feet) < 8f)
                .OrderBy(x => Vector3.Distance(x.transform.position, Feet)).FirstOrDefault();
            if (other != null)
            {
                _wrongGrabOnce = true;
                Vector3 before = other.transform.position;
                Note($"clumsy: picks up {other.name} by mistake and puts it back");
                bool ok = false;
                yield return PickUp(other, false, r => ok = r);
                if (ok)
                {
                    yield return Frames(30);
                    _lmb = false;
                    yield return Frames(60);
                    if (other.transform.position.y < _floorY + 0.3f) Detail($"{other.name} ended up on the floor");
                }
            }
        }

        // Drop the step's part on the floor once and see whether it comes back.
        if (!_droppedOnFloorOnce && step is SnapObjectToZoneStep snap)
        {
            var obj = Get<GameObject>(snap, "objectToSnap");
            var g = obj != null ? obj.GetComponent<GrabbableObject>() : null;
            if (g != null && g.canGrab && !g.inSnapPosition)
            {
                _droppedOnFloorOnce = true;
                Note($"clumsy: drops {g.name} on the floor");
                bool ok = false;
                yield return PickUp(g, false, r => ok = r);
                if (ok)
                {
                    // Back away from the bench and let go over open floor.
                    yield return LookAt(Eye + Vector3.ProjectOnPlane(-_cam.forward, Vector3.up).normalized * 2f, 3f, 1.5f);
                    _keys.Add(Key.W);
                    yield return Frames(20);
                    _keys.Remove(Key.W);
                    yield return LookAt(Feet + Vector3.ProjectOnPlane(_cam.forward, Vector3.up).normalized * 1.5f, 2f, 1f);
                    _lmb = false;
                    yield return WaitFor(() => false, 4f);
                    float dy = g.transform.position.y - _floorY;
                    bool respawned = Vector3.Distance(g.transform.position, g.respawnPos) < 0.3f;
                    Detail($"{g.name} after 4 s: {(respawned ? "back at its start spot" : $"{dy:0.00} m above the floor at {Fmt(g.transform.position)}")}");
                    if (g.transform.position.y < _floorY - 0.5f) Finding($"{g.name} fell through the floor");
                }
            }
        }
    }

    // ================================================================== end checks

    private IEnumerator CheckEndState()
    {
        yield return Frames(5);
        if (InPoi) Finding("the lab ended with the view still in a close-up");
        if (!CanMove) Detail("player cannot move after the last step (may be intended)");
        foreach (var g in FindObjectsByType<GrabbableObject>(FindObjectsSortMode.None))
            if (g.transform.position.y < _floorY - 1f && g.gameObject != Equipped)
                Finding($"{g.name} is below the floor at the end ({Fmt(g.transform.position)})");
    }
}
#endif
