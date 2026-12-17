using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One lab's assessment data: Resources/StudyQuestions/&lt;sceneName&gt;.json. Every question is built from it.
/// </summary>
[System.Serializable]
public class LabQuestionBank
{
    public string sceneName;
    public string displayName;
    [Tooltip("The lab's steps as the participant would describe them, in order, one short line each.")]
    public string[] steps;
    [Tooltip("Index in steps of the trigger (the click the surprise follows). Needs at least 2 steps before and after it.")]
    public int triggerIndex;
    [Tooltip("Finishes 'right before you ...', e.g. 'turned on the rotary evaporator'.")]
    public string triggerText;
    [Tooltip("What the surprise looked like, e.g. 'The flask wobbled in a small orbit'.")]
    public string surpriseText;
    [Tooltip("Optional made-up surprises for this lab. Without them, other labs' surprises are used as foils.")]
    public string[] foilSurprises;
    [Tooltip("Invented step that fits the lab but is never done: the 'never done' lure for the before-trigger MC item.")]
    public string lureBefore;
    [Tooltip("Invented step that is never done: the 'never done' lure for the after-trigger MC item.")]
    public string lureAfter;

    public static LabQuestionBank Load(string sceneName)
    {
        var file = Resources.Load<TextAsset>("StudyQuestions/" + sceneName);
        if (file == null) return null;
        var bank = JsonUtility.FromJson<LabQuestionBank>(file.text);
        if (bank.steps == null || bank.triggerIndex < 2 || bank.triggerIndex > bank.steps.Length - 3)
        {
            Debug.LogError($"StudyQuestions/{sceneName}.json: triggerIndex needs 2 steps before and 2 after it.");
            return null;
        }
        return bank;
    }
}

/// <summary>
/// The Assessment and End scenes. What it shows depends on the study run's current stop:
///  Recall: free recall of the step before / after the trigger for every lab, then multiple choice with fixed
///  lures (same-side neighbour, boundary swap, invented step), then ordering of the four window steps
///  (B2, B1, A1, A2). Odd lab positions ask the before item first, even positions the after item first.
///  Events: for each lab, what happened at the trigger (real surprise among foils) and a 1-5 surprise rating.
///  End: thank-you screen with the run's conditions.
/// Opened without a study run, it runs Recall then Events for every lab in StudyConfig (demo).
/// Answers go to StudyLogger.RecordAnswer.
/// </summary>
public class AssessmentController : MonoBehaviour
{
    private enum Kind { Choice, FreeText, Order }

    private class Question
    {
        public string phase, lab, type, text;
        public Kind kind = Kind.Choice;
        public string[] options;          // Choice: the buttons; Order: the four cards in their shuffled start order
        public string[] optionTags;       // Choice: correct / same_side / boundary_swap / never_done per option
        public string[] correctOrder;     // Order: B2, B1, A1, A2
        public int correct = -1; // -1: no right answer (rating, free text)
        public bool surpriseOn;
        public int labPosition;
    }

    private const string NothingHappened = "Nothing unusual happened; it just started normally.";

    private readonly List<Question> _questions = new();
    private int _index;
    private float _shownAt;
    private StudyManager.StopKind _kind;
    private bool _demo;
    private string _typed = "";
    private readonly List<string> _placed = new();

    private void Start()
    {
        StudyGUI.FreeCursor();
        StudyManager study = StudyManager.Instance;
        _demo = study == null || !study.StudyRunning;
        _kind = _demo
            ? (SceneManager.GetActiveScene().name == (study?.Config?.endScene ?? "End") ? StudyManager.StopKind.End : StudyManager.StopKind.Recall)
            : study.CurrentStop.kind;
        Build();
    }

    private void Build()
    {
        _questions.Clear();
        _index = 0;
        _shownAt = Time.realtimeSinceStartup;
        if (_kind == StudyManager.StopKind.End) return;

        StudyManager study = StudyManager.Instance;
        List<string> labs = !_demo ? study.LabsInRun
            : study != null && study.Config != null ? study.Config.labs.Select(l => l.sceneName).ToList() : new List<string>();
        List<LabQuestionBank> banks = labs.Select(LabQuestionBank.Load).Where(b => b != null).ToList();
        foreach (string missing in labs.Where(l => banks.All(b => b.sceneName != l)))
            Debug.LogWarning($"Assessment: no Resources/StudyQuestions/{missing}.json, so that lab is not asked about.");

        var rng = new System.Random((study?.ParticipantId ?? "demo").GetHashCode() + (int)_kind);
        if (_kind == StudyManager.StopKind.Recall)
        {
            // All free recall first, then all multiple choice, then all ordering: MC options and ordering
            // cards show the answers. labPosition is the lab's 1-based place in the run; odd positions ask
            // the before item first, even positions the after item first.
            var positioned = banks.Select(b => (bank: b, pos: labs.IndexOf(b.sceneName) + 1)).ToList();
            foreach (var (b, pos) in positioned) AddFreeRecall(b, pos, study);
            foreach (var (b, pos) in positioned) AddChoiceRecall(b, pos, study, rng);
            foreach (var (b, pos) in positioned) AddOrdering(b, pos, study, rng);
            return;
        }
        foreach (LabQuestionBank bank in banks)
            AddEvents(bank, banks, study != null && study.IsSurpriseLab(bank.sceneName), rng);
    }

    private static bool BeforeFirst(int labPosition) => labPosition % 2 == 1;

    private Question NewQ(string type, LabQuestionBank b, int pos, StudyManager study, string text, Kind kind) =>
        new Question
        {
            phase = "recall", lab = b.sceneName, type = type, text = text, kind = kind, labPosition = pos,
            surpriseOn = study != null && study.IsSurpriseLab(b.sceneName),
        };

    // FR-B / FR-A: typed answer, scored later by hand with the rubric.
    private void AddFreeRecall(LabQuestionBank b, int pos, StudyManager study)
    {
        Question Fr(string side, string id) => NewQ(id, b, pos, study,
            $"In the <b>{b.displayName}</b> lab, what did you do right <b>{side}</b> you {b.triggerText}?\n" +
            "<size=15>Type the step in your own words. If you don't remember, make your best guess.</size>", Kind.FreeText);
        Question before = Fr("before", "FR-B"), after = Fr("after", "FR-A");
        _questions.AddRange(BeforeFirst(pos) ? new[] { before, after } : new[] { after, before });
    }

    // MC-B / MC-A: the right step plus three fixed lures (same-side neighbour, boundary swap, invented step).
    private void AddChoiceRecall(LabQuestionBank b, int pos, StudyManager study, System.Random rng)
    {
        int t = b.triggerIndex;
        string[] s = b.steps;
        string Invented(string lure, int avoid1, int avoid2) => !string.IsNullOrEmpty(lure) ? lure
            : s.Where((x, i) => i != t && i != avoid1 && i != avoid2 && i != t - 2 && i != t + 2).OrderBy(_ => rng.Next()).First();

        // Labs without drafted lures (lureBefore/lureAfter) fall back to another real step, tagged other_step.
        Question Mc(string id, string side, int right, int sameSide, int swap, string invented, bool drafted)
        {
            Question q = NewQ(id, b, pos, study, $"In the <b>{b.displayName}</b> lab, which step did you do right <b>{side}</b> you {b.triggerText}?", Kind.Choice);
            var opts = new List<(string text, string tag)>
            {
                (s[right], "correct"), (s[sameSide], "same_side"), (s[swap], "boundary_swap"), (invented, drafted ? "never_done" : "other_step"),
            }.OrderBy(_ => rng.Next()).ToList();
            q.options = opts.Select(o => o.text).ToArray();
            q.optionTags = opts.Select(o => o.tag).ToArray();
            q.correct = opts.FindIndex(o => o.tag == "correct");
            return q;
        }
        Question before = Mc("MC-B", "before", t - 1, t - 2, t + 1, Invented(b.lureBefore, t - 1, t + 1), !string.IsNullOrEmpty(b.lureBefore));
        Question after = Mc("MC-A", "after", t + 1, t + 2, t - 1, Invented(b.lureAfter, t - 1, t + 1), !string.IsNullOrEmpty(b.lureAfter));
        _questions.AddRange(BeforeFirst(pos) ? new[] { before, after } : new[] { after, before });
    }

    // ORD: the four window steps as cards, clicked into order.
    private void AddOrdering(LabQuestionBank b, int pos, StudyManager study, System.Random rng)
    {
        int t = b.triggerIndex;
        string[] window = { b.steps[t - 2], b.steps[t - 1], b.steps[t + 1], b.steps[t + 2] };
        string[] shuffled;
        do shuffled = window.OrderBy(_ => rng.Next()).ToArray(); while (shuffled.SequenceEqual(window));
        Question q = NewQ("ORD", b, pos, study,
            $"In the <b>{b.displayName}</b> lab, put these four steps in the order you did them.\n" +
            "<size=15>Click the steps from first to last.</size>", Kind.Order);
        q.options = shuffled;
        q.correctOrder = window;
        _questions.Add(q);
    }

    private void AddEvents(LabQuestionBank b, List<LabQuestionBank> all, bool surpriseOn, System.Random rng)
    {
        IEnumerable<string> foilPool = b.foilSurprises != null && b.foilSurprises.Length >= 2
            ? b.foilSurprises
            : all.Where(o => o != b && !string.IsNullOrEmpty(o.surpriseText)).Select(o => o.surpriseText);
        var foils = foilPool.OrderBy(_ => rng.Next()).Take(2).ToList();
        foils.Add(surpriseOn ? NothingHappened : b.surpriseText);

        var q = Add("events", b, "event_recognition", $"In the <b>{b.displayName}</b> lab, what happened when you {b.triggerText}?",
            surpriseOn ? b.surpriseText : NothingHappened, foils.ToArray(), rng);
        q.surpriseOn = surpriseOn;

        _questions.Add(new Question
        {
            phase = "events", lab = b.sceneName, type = "surprise_rating", surpriseOn = surpriseOn,
            text = $"In the <b>{b.displayName}</b> lab, how surprising was the moment you {b.triggerText}?\n1 = not at all, 5 = very surprising",
            options = new[] { "1", "2", "3", "4", "5" },
        });
    }

    private Question Add(string phase, LabQuestionBank b, string type, string text, string answer, string[] foils, System.Random rng)
    {
        string[] options = foils.Append(answer).Distinct().OrderBy(_ => rng.Next()).ToArray();
        var q = new Question { phase = phase, lab = b.sceneName, type = type, text = text, options = options, correct = System.Array.IndexOf(options, answer) };
        _questions.Add(q);
        return q;
    }

    // Button answers; the study run test also calls this for every kind (cards submitted in their shown order).
    private void Answer(int chosen)
    {
        Question q = _questions[_index];
        Record(q.kind == Kind.Choice ? chosen : -1, q.kind == Kind.FreeText ? "(no answer)" : null, q.kind == Kind.Order ? q.options : null);
    }

    private void Record(int chosen, string freeText, string[] order)
    {
        Question q = _questions[_index];
        var rec = new StudyAnswerRecord
        {
            phase = q.phase, lab_id = q.lab, lab_position = q.labPosition, question_type = q.type, question = q.text,
            options = q.options, correct_index = q.correct, chosen_index = chosen,
            correct = q.correct < 0 || chosen == q.correct,
            surprise_on = q.surpriseOn, response_ms = (long)((Time.realtimeSinceStartup - _shownAt) * 1000f),
        };
        if (q.optionTags != null && chosen >= 0) rec.chosen_tag = q.optionTags[chosen];
        if (q.kind == Kind.FreeText) { rec.free_text = freeText ?? ""; rec.correct = false; } // hand-scored with the rubric
        if (q.kind == Kind.Order)
        {
            rec.correct_order = q.correctOrder;
            rec.chosen_order = order;
            rec.order_positions_correct = order.Where((x, i) => x == q.correctOrder[i]).Count();
            // Boundary: both before-steps placed ahead of both after-steps.
            int lastB = Mathf.Max(System.Array.IndexOf(order, q.correctOrder[0]), System.Array.IndexOf(order, q.correctOrder[1]));
            int firstA = Mathf.Min(System.Array.IndexOf(order, q.correctOrder[2]), System.Array.IndexOf(order, q.correctOrder[3]));
            rec.order_boundary_correct = lastB < firstA;
            rec.correct = rec.order_positions_correct == 4;
        }
        StudyLogger.RecordAnswer(rec);

        _index++;
        _typed = "";
        _placed.Clear();
        _shownAt = Time.realtimeSinceStartup;
        if (_index < _questions.Count) return;

        StudyLogger.Save();
        if (!_demo) StudyManager.Instance.Advance();
        else if (_kind == StudyManager.StopKind.Recall) { _kind = StudyManager.StopKind.Events; Build(); }
        else _kind = StudyManager.StopKind.End;
    }

    private void OnGUI()
    {
        StudyGUI.BeginPanel();
        if (_kind == StudyManager.StopKind.End) DrawEnd();
        else if (_questions.Count == 0) DrawEmpty();
        else DrawQuestion(_questions[_index]);
        StudyGUI.EndPanel();
    }

    private void DrawQuestion(Question q)
    {
        string part = _kind != StudyManager.StopKind.Recall ? "Part 2: what happened"
            : q.kind == Kind.FreeText ? "Part 1: the steps (in your own words)"
            : q.kind == Kind.Order ? "Part 1: the steps (order)" : "Part 1: the steps (choose one)";
        GUILayout.Label($"{part}   ·   question {_index + 1} of {_questions.Count}", StudyGUI.Small);
        GUILayout.Space(10);
        GUILayout.Label(q.text, StudyGUI.Body);
        GUILayout.Space(16);
        if (q.kind == Kind.FreeText) { DrawFreeText(); return; }
        if (q.kind == Kind.Order) { DrawOrder(q); return; }

        bool rating = q.correct < 0;
        if (rating) GUILayout.BeginHorizontal();
        for (int i = 0; i < q.options.Length; i++)
        {
            if (GUILayout.Button(q.options[i], StudyGUI.Button, rating ? GUILayout.Height(60) : GUILayout.MinHeight(46)))
                Answer(i);
            if (!rating) GUILayout.Space(4);
        }
        if (rating) GUILayout.EndHorizontal();
    }

    private static GUIStyle _textBox;

    private void DrawFreeText()
    {
        _textBox ??= new GUIStyle(GUI.skin.textArea) { fontSize = 18, wordWrap = true, padding = new RectOffset(10, 10, 8, 8) };
        GUI.SetNextControlName("freeRecall");
        _typed = GUILayout.TextArea(_typed, 300, _textBox, GUILayout.Height(110));
        if (GUI.GetNameOfFocusedControl() != "freeRecall") GUI.FocusControl("freeRecall");
        GUILayout.Space(12);
        GUI.enabled = !string.IsNullOrWhiteSpace(_typed);
        if (GUILayout.Button("Next", StudyGUI.Button, GUILayout.Height(46))) Record(-1, _typed.Trim(), null);
        GUI.enabled = true;
    }

    private void DrawOrder(Question q)
    {
        GUILayout.Label("Your order:", StudyGUI.Small);
        for (int i = 0; i < 4; i++)
            GUILayout.Label(i < _placed.Count ? $"{i + 1}.  {_placed[i]}" : $"{i + 1}.  ...", StudyGUI.Body);
        GUILayout.Space(10);
        foreach (string card in q.options)
        {
            GUI.enabled = !_placed.Contains(card);
            if (GUILayout.Button(card, StudyGUI.Button, GUILayout.MinHeight(42))) _placed.Add(card);
            GUILayout.Space(3);
        }
        GUI.enabled = true;
        GUILayout.Space(8);
        GUILayout.BeginHorizontal();
        GUI.enabled = _placed.Count > 0;
        if (GUILayout.Button("Start over", StudyGUI.Button, GUILayout.Height(42), GUILayout.Width(180))) _placed.Clear();
        GUI.enabled = _placed.Count == 4;
        if (GUILayout.Button("Confirm order", StudyGUI.Button, GUILayout.Height(42))) Record(-1, null, _placed.ToArray());
        GUI.enabled = true;
        GUILayout.EndHorizontal();
    }

    private void DrawEmpty()
    {
        GUILayout.Label("No assessment questions were found.", StudyGUI.Title);
        GUILayout.Label("Add Resources/StudyQuestions/<scene>.json for each lab (see Study_Framework_API.md).", StudyGUI.Body);
        if (GUILayout.Button("Continue", StudyGUI.Button, GUILayout.Height(46)))
        {
            if (!_demo) StudyManager.Instance.Advance();
            else _kind = StudyManager.StopKind.End;
        }
    }

    private void DrawEnd()
    {
        GUILayout.Label("Thank you!", StudyGUI.Title);
        GUILayout.Space(10);
        GUILayout.Label("You have finished the study. Your answers have been saved.", StudyGUI.Body);
        StudyManager study = StudyManager.Instance;
        if (study != null)
        {
            GUILayout.Space(10);
            var labs = study.LabsInRun.Count > 0 ? study.LabsInRun : study.Config.labs.Select(l => l.sceneName).ToList();
            GUILayout.Label($"<b>Demo summary</b>  ·  {study.ParticipantId}, group {study.ParticipantGroup}\n" +
                string.Join("\n", labs.Select((l, i) => $"{i + 1}. {l}: {(study.IsSurpriseLab(l) ? "surprise" : "routine")}")), StudyGUI.Body);
        }
        GUILayout.FlexibleSpace();
        if (WebDownload.Supported && StudyLogger.HasData)
        {
            // In the browser the saved JSON stays in the browser's storage, so the participant downloads it.
            GUILayout.Label("Please download your data file and send it to the researcher.", StudyGUI.Body);
            if (GUILayout.Button("Download data file", StudyGUI.Button, GUILayout.Height(46)))
                WebDownload.SaveText(StudyLogger.SessionFileName, StudyLogger.SessionJson);
            GUILayout.Space(8);
        }
        if (GUILayout.Button("Back to the Menu", StudyGUI.Button, GUILayout.Height(46)))
        {
            study?.EndStudy();
            SceneManager.LoadScene("Menu");
        }
    }
}
