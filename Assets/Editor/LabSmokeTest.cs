using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Plays a lab scene through on its own, with the surprise forced on, and writes what happened to
/// Logs/LabSmokeTest_&lt;scene&gt;.txt. Shared by every lab. Each step is done the way the player would do it where
/// that is easy to fake: clicks go through StepClickTarget, snap steps put the part in its zone's snap point,
/// and anything else (walk-ins, panels) is completed after a short wait. It then checks that the surprise target
/// moved during the event and ended where it started.
/// </summary>
[InitializeOnLoad]
public static class LabSmokeTest
{
    private const string QueueKey = "LabSmokeTest.Queue";
    private const float StepWait = 0.8f, StuckSeconds = 6f, MaxSeconds = 240f;

    static LabSmokeTest()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        if (EditorApplication.isPlaying && Queue.Count > 0) Runner.Begin();
    }

    [MenuItem("Tools/Study/Smoke Test/Open Scene")]
    private static void TestOpenScene() => Start(EditorSceneManager.GetActiveScene().name);

    [MenuItem("Tools/Study/Smoke Test/All Blender-Kit Labs")]
    private static void TestKitLabs() => Start("PumpStation", "Titration", "WaterQuality", "OhmsLaw",
        "BloodPressure", "GelElectrophoresis", "StreakPlate", "FlameTest");

    public static void Start(params string[] scenes)
    {
        if (EditorApplication.isPlaying) return;
        Queue = scenes.ToList();
        NextScene();
    }

    private static List<string> Queue
    {
        get => SessionState.GetString(QueueKey, "").Split('|').Where(s => s.Length > 0).ToList();
        set => SessionState.SetString(QueueKey, string.Join("|", value));
    }

    private static void NextScene()
    {
        List<string> queue = Queue;
        if (queue.Count == 0) return;
        EditorSceneManager.OpenScene($"Assets/Scenes/{queue[0]}.unity");
        EditorApplication.EnterPlaymode();
    }

    private static void OnPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredPlayMode && Queue.Count > 0) Runner.Begin();
        if (change == PlayModeStateChange.EnteredEditMode && Queue.Count > 0 && SessionState.GetBool("LabSmokeTest.Done", false))
        {
            SessionState.SetBool("LabSmokeTest.Done", false);
            List<string> queue = Queue;
            queue.RemoveAt(0);
            Queue = queue;
            NextScene();
        }
    }

    private static class Runner
    {
        private static readonly StringBuilder Log = new();
        private static double _start, _stepSince, _lastAct;
        private static SequenceStep _step;
        private static string _scene;
        private static Transform _target;
        private static Dictionary<Renderer, Vector3> _rest;
        private static float _peak;
        private static bool _eventSeen, _finished;
        private static double _manualUntil;
        private static SequenceStep _forcedStep;
        private static void OnFinished() => _finished = true;

        public static void Begin()
        {
            _scene = Queue[0];
            Application.runInBackground = true; // keeps play mode running while Unity is not the front app
            Log.Clear();
            Log.AppendLine($"Smoke test {_scene}, {System.DateTime.Now}");
            _start = EditorApplication.timeSinceStartup;
            _step = null;
            _target = null;
            _rest = null;
            _peak = 0f;
            _eventSeen = false;
            _finished = false;
            _manualUntil = 0;
            _forcedStep = null;
            SceneSequenceManager.SequenceFinished += OnFinished;
            EditorApplication.update += Tick;
        }

        private static double Now => EditorApplication.timeSinceStartup;

        private static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
            if (_finished) { Finish("sequence finished"); return; }

            if (StudyManager.Instance != null && StudyManager.Instance.Override != StudyManager.SurpriseOverride.AlwaysOn)
                StudyManager.Instance.Override = StudyManager.SurpriseOverride.AlwaysOn;

            SceneSequenceManager seq = SceneSequenceManager.Current;
            if (seq == null) { if (Now - _start > 20) Finish("no SceneSequenceManager"); return; }
            if (Now - _start > MaxSeconds) { Finish("timed out"); return; }

            SequenceStep cur = seq.CurrentStep;
            if (cur == null) return;
            if (cur.Complete && cur == seq.Steps[seq.Steps.Count - 1]) { Finish("sequence finished"); return; }

            if (cur != _step)
            {
                bool leftTrigger = _step != null && IsTrigger(_step);
                _step = cur;
                _stepSince = _lastAct = Now;
                Log.AppendLine($"{Now - _start,6:0.0}s  {cur.name} [{cur.GetType().Name}]");
                if (_target == null) FindTarget();
                if (cur is SurpriseEventStep) { _eventSeen = true; Log.AppendLine("        surprise hold started"); }
                else if (_eventSeen && _rest != null) CheckRest();
                else if (leftTrigger && _rest != null && !_eventSeen)
                {
                    // No surprise step was inserted: play the target's surprise directly so the clip still gets checked.
                    var anim = _target.GetComponent<SurpriseAnimation>();
                    Log.AppendLine(anim != null
                        ? "        NO surprise hold after the trigger; playing the target's SurpriseAnimation directly"
                        : "        NO surprise hold after the trigger, and the target has no SurpriseAnimation");
                    if (anim != null) { anim.Play(3f); _manualUntil = Now + 3.5; }
                }
                if (_target != null && _rest == null && IsTrigger(cur)) _rest = Pose();
            }

            if (cur is SurpriseEventStep || Now < _manualUntil)
            {
                if (_rest != null) _peak = Mathf.Max(_peak, Pose().Where(kv => _rest.ContainsKey(kv.Key))
                    .Select(kv => Vector3.Distance(kv.Value, _rest[kv.Key])).DefaultIfEmpty(0f).Max());
                return;
            }
            if (_manualUntil > 0) { _manualUntil = 0; CheckRest(); }

            // A step with a Continue button (completeType ContinueButton) waits for the panel's button after it completes.
            if (cur.Complete && Now - _lastAct > StepWait && Now - _stepSince > StepWait)
            {
                Log.AppendLine("        pressing Continue");
                UIEvents.FloatingPanelContinueButtonPressed.Invoke();
                _lastAct = Now;
                return;
            }
            if (Now - _stepSince < StepWait || Now - _lastAct < StepWait || cur.Complete) return;
            if (Now - _stepSince > StuckSeconds)
            {
                if (_forcedStep == cur) return;
                _forcedStep = cur;
                Log.AppendLine("        STUCK, forcing CompleteStep()");
                cur.CompleteStep();
                return;
            }
            Act(cur);
            _lastAct = Now;
        }

        private static bool IsTrigger(SequenceStep step)
        {
            StudyConfig cfg = StudyManager.Instance != null ? StudyManager.Instance.Config : null;
            var lab = cfg != null ? cfg.labs.FirstOrDefault(l => l.sceneName == _scene) : null;
            return lab != null && step.name == lab.triggerStepName;
        }

        private static void FindTarget()
        {
            StudyConfig cfg = StudyManager.Instance != null ? StudyManager.Instance.Config : null;
            var lab = cfg != null ? cfg.labs.FirstOrDefault(l => l.sceneName == _scene) : null;
            if (lab == null) return;
            string name = lab.surpriseTargetName.Split(',')[0].Trim();
            _target = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(t => t.name == name);
            Log.AppendLine(_target != null ? $"        surprise target {name}" : $"        surprise target {name} NOT FOUND");
        }

        private static Dictionary<Renderer, Vector3> Pose() =>
            _target.GetComponentsInChildren<Renderer>().ToDictionary(r => r, r => r.bounds.center);

        private static void CheckRest()
        {
            Dictionary<Renderer, Vector3> now = Pose();
            float drift = now.Where(kv => _rest.ContainsKey(kv.Key)).Select(kv => Vector3.Distance(kv.Value, _rest[kv.Key]))
                .DefaultIfEmpty(0f).Max();
            Log.AppendLine($"        surprise: moved up to {_peak * 100f:0.0} cm during the hold, " +
                           $"{drift * 1000f:0.0} mm from the trigger pose afterwards (routine motion counts too)");
            _rest = null;
        }

        private static void Act(SequenceStep step)
        {
            // Clicks
            var clicks = Object.FindObjectsByType<StepClickTarget>(FindObjectsSortMode.None)
                .Where(c => c.bindings.Any(b => b.step == step)).ToList();
            // A player can't click a part whose collider is off (a builder turns it off while an action runs).
            if (clicks.Count > 0 && clicks.All(c => c.TryGetComponent(out Collider col) && !col.enabled)) return;
            clicks = clicks.Where(c => !c.TryGetComponent(out Collider col) || col.enabled).ToList();
            if (clicks.Count > 0)
            {
                foreach (StepClickTarget c in clicks) c.Click();
                Log.AppendLine($"        clicked {string.Join(", ", clicks.Select(c => c.name))}");
                return;
            }

            // Snaps: a SnapObjectToZoneStep, or a close-up with PoiAlignedSnap on the step.
            SnapZoneNew zone = Field<SnapZoneNew>(step, "zoneToSnapTo");
            GrabbableObject part = Field<GameObject>(step, "objectToSnap")?.GetComponent<GrabbableObject>();
            var poi = step.GetComponent<PoiAlignedSnap>();
            if (poi != null)
            {
                zone = Field<SnapZoneNew>(poi, "zone");
                part = Field<GrabbableObject>(poi, "part");
            }
            if (zone != null && part != null)
            {
                if (zone.SnappedObject == part) return; // snapped here: wait for the step to notice
                part.inSnapPosition = false; // still marked as snapped in an earlier zone
                Transform point = zone.snapPoint != null ? zone.snapPoint : zone.transform;
                if (part.rb != null) { part.rb.linearVelocity = Vector3.zero; part.rb.angularVelocity = Vector3.zero; }
                part.transform.SetPositionAndRotation(point.position, point.rotation);
                typeof(SnapZoneNew).GetField("snapCandidate", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(zone, part);
                Log.AppendLine($"        put {part.name} in {zone.name}");
                return;
            }

            // Walk-ins and anything else
            Log.AppendLine("        completed directly");
            step.CompleteStep();
        }

        private static T Field<T>(object o, string name) where T : class
        {
            for (System.Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (f != null) return f.GetValue(o) as T;
            }
            return null;
        }

        private static void Finish(string why)
        {
            EditorApplication.update -= Tick;
            SceneSequenceManager.SequenceFinished -= OnFinished;
            Log.AppendLine($"END: {why} after {Now - _start:0.0}s; surprise hold seen: {_eventSeen}");
            Directory.CreateDirectory("Logs");
            File.WriteAllText($"Logs/LabSmokeTest_{_scene}.txt", Log.ToString());
            SessionState.SetBool("LabSmokeTest.Done", true);
            EditorApplication.ExitPlaymode();
        }
    }
}
