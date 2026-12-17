using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > Study > Smoke Test > Study Run Flow: plays the Menu, starts a study run and walks every stop of it,
/// skipping each lab after a few seconds, answering the assessment with the first option each time.
/// It checks the flow, not the labs (LabSmokeTest does those). Writes Logs/StudyRunTest.txt.
/// </summary>
[InitializeOnLoad]
public static class StudyRunTest
{
    private const string Key = "StudyRunTest.Running";
    private static readonly StringBuilder Log = new();
    private static string _scene;
    private static double _since;

    static StudyRunTest()
    {
        EditorApplication.playModeStateChanged += change =>
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false)) Begin();
            if (change == PlayModeStateChange.ExitingPlayMode) SessionState.SetBool(Key, false);
        };
    }

    [MenuItem("Tools/Study/Smoke Test/Study Run Flow")]
    private static void Run()
    {
        if (EditorApplication.isPlaying) return;
        SessionState.SetBool(Key, true);
        EditorSceneManager.OpenScene("Assets/Scenes/Menu.unity");
        EditorApplication.EnterPlaymode();
    }

    private static void Begin()
    {
        Application.runInBackground = true;
        Log.Clear();
        Log.AppendLine($"Study run flow test, {System.DateTime.Now}");
        _scene = null;
        _since = EditorApplication.timeSinceStartup;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
        StudyManager study = StudyManager.Instance;
        double now = EditorApplication.timeSinceStartup;
        string scene = SceneManager.GetActiveScene().name;
        if (scene != _scene) { _scene = scene; _since = now; }
        if (study == null || now - _since < 3.0) return;

        if (!study.StudyRunning)
        {
            if (scene == "Menu" && Log.Length < 80)
            {
                study.StartStudy("PTEST", StudyManager.Group.A);
                Log.AppendLine("Run: " + string.Join(" > ", study.Stops.Select(s => $"{s.kind}:{s.scene}")));
                _since = now;
                return;
            }
            Finish("study run ended in " + scene);
            return;
        }

        StudyManager.Stop stop = study.CurrentStop;
        switch (stop.kind)
        {
            case StudyManager.StopKind.Recall:
            case StudyManager.StopKind.Events:
            {
                var assessment = Object.FindAnyObjectByType<AssessmentController>();
                var questions = (System.Collections.IList)typeof(AssessmentController)
                    .GetField("_questions", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(assessment);
                Log.AppendLine($"{stop.kind}: {questions.Count} questions");
                MethodInfo answer = typeof(AssessmentController).GetMethod("Answer", BindingFlags.NonPublic | BindingFlags.Instance);
                int count = questions.Count;
                for (int i = 0; i < count && study.CurrentStop == stop; i++) answer.Invoke(assessment, new object[] { 0 });
                if (count == 0) study.Advance();
                break;
            }
            case StudyManager.StopKind.End:
                Log.AppendLine("End scene reached");
                Finish("finished");
                return;
            default:
            {
                SceneSequenceManager sequence = Object.FindAnyObjectByType<SceneSequenceManager>();
                var steps = sequence != null ? sequence.Steps : null;
                Log.AppendLine($"{stop.kind}: {scene}  steps={steps?.Count ?? 0}  surpriseStep={steps?.Any(s => s is SurpriseEventStep) ?? false}  " +
                    $"surpriseOn={study.IsSurpriseOnForActiveLab()}  questionSteps={steps?.Count(s => s is QuestionStep) ?? 0}  guidanceOff={SequenceStep.GuidanceOff}");
                study.Advance();
                break;
            }
        }
        _since = now;
    }

    private static void Finish(string why)
    {
        Log.AppendLine("END: " + why);
        System.IO.Directory.CreateDirectory("Logs");
        System.IO.File.WriteAllText("Logs/StudyRunTest.txt", Log.ToString());
        EditorApplication.update -= Tick;
        EditorApplication.ExitPlaymode();
    }
}
