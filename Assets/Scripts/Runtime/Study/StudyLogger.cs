using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>
/// Collects the study records (session, labs, steps, surprise events) and hands them to a data sink.
/// The default sink writes JSON under persistentDataPath/StudyData; a Firebase sink can replace it later
/// by implementing IStudyDataSink and assigning StudyLogger.Sink. Also prints step and lab timings to the
/// Console so lab length can be measured.
/// </summary>
public static class StudyLogger
{
    public static IStudyDataSink Sink = new LocalJsonSink();

    private static StudySessionRecord _session;
    private static StudyLabRecord _lab;
    private static StudyStepRecord _step;
    private static StudyEventRecord _event;
    private static float _sessionStart;

    public static float CurrentStepSeconds => _step != null ? (NowMs() - _step.started_at_ms) / 1000f : 0f;
    public static float CurrentLabSeconds => _lab != null ? (NowMs() - _lab.started_at_ms) / 1000f : 0f;

    private static long NowMs() => (long)((Time.realtimeSinceStartup - _sessionStart) * 1000f);

    public static void BeginSession(string participantId, string group)
    {
        _sessionStart = Time.realtimeSinceStartup;
        _session = new StudySessionRecord
        {
            participant_id = participantId,
            group = group,
            build_version = Application.version,
            started_at = DateTime.UtcNow.ToString("o"),
        };

        SceneSequenceManager.StepStarted -= OnStepStarted;
        SceneSequenceManager.StepCompleted -= OnStepCompleted;
        SceneSequenceManager.SequenceFinished -= OnSequenceFinished;
        SceneSequenceManager.StepStarted += OnStepStarted;
        SceneSequenceManager.StepCompleted += OnStepCompleted;
        SceneSequenceManager.SequenceFinished += OnSequenceFinished;
    }

    public static void SetGroup(string group)
    {
        if (_session != null) _session.group = group;
    }

    public static void BeginLab(string labId, int labIndex, bool surpriseOn)
    {
        if (_session == null) return;

        _lab = new StudyLabRecord
        {
            lab_id = labId,
            lab_index = labIndex,
            surprise_on = surpriseOn,
            started_at_ms = NowMs(),
            ended_at_ms = -1,
        };
        _session.labs.Add(_lab);
    }

    public static void EndLab()
    {
        if (_lab == null || _lab.ended_at_ms >= 0) return;

        _lab.ended_at_ms = NowMs();
        LogTimingSummary(_lab);
    }

    public static void EventStarted(bool surpriseOn)
    {
        if (_lab == null) return;

        _event = new StudyEventRecord { surprise_on = surpriseOn, event_started_at_ms = NowMs(), event_ended_at_ms = -1 };
        _lab.events.Add(_event);
    }

    public static void EventEnded()
    {
        if (_event == null) return;

        _event.event_ended_at_ms = NowMs();
        _event = null;
    }

    /// <summary>One assessment answer (AssessmentController).</summary>
    public static void RecordAnswer(StudyAnswerRecord answer)
    {
        _session?.answers.Add(answer);
    }

    public static void Save()
    {
        if (_session == null || (_session.labs.Count == 0 && _session.answers.Count == 0)) return;
        Sink?.Write(_session);
    }

    /// <summary>True once the session has anything worth saving.</summary>
    public static bool HasData => _session != null && (_session.labs.Count > 0 || _session.answers.Count > 0);

    /// <summary>File name the local sink uses for this session (also the web download name).</summary>
    public static string SessionFileName => _session == null ? "study.json" : LocalJsonSink.FileName(_session);

    /// <summary>The whole session as JSON, e.g. for the web build's download button.</summary>
    public static string SessionJson => _session == null ? "{}" : JsonUtility.ToJson(_session, true);

    private static void OnStepStarted(SequenceStep step)
    {
        if (_lab == null) return;

        _step = new StudyStepRecord
        {
            step_index = _lab.steps.Count + 1,
            step_id = step.gameObject.name,
            step_name = step.SequenceStepName,
            step_position = StepPosition(step),
            started_at_ms = NowMs(),
            completed_at_ms = -1,
        };
        _lab.steps.Add(_step);
    }

    private static void OnStepCompleted(SequenceStep step)
    {
        if (_step == null || _step.step_id != step.gameObject.name) return;

        _step.completed_at_ms = NowMs();
        _step.duration_ms = _step.completed_at_ms - _step.started_at_ms;
        Debug.Log($"[Study] {_lab.lab_id} step {_step.step_index} '{_step.step_id}' took {_step.duration_ms / 1000f:0.0}s");
        _step = null;
    }

    private static void OnSequenceFinished()
    {
        EndLab();
        Save();
    }

    /// <summary>Position relative to the surprise step: pre, trigger, event, post, or other.</summary>
    private static string StepPosition(SequenceStep step)
    {
        SceneSequenceManager sequence = SceneSequenceManager.Current;
        if (sequence == null) return "other";

        int index = -1, eventIndex = -1;
        for (int i = 0; i < sequence.Steps.Count; i++)
        {
            if (sequence.Steps[i] == step) index = i;
            if (sequence.Steps[i] is SurpriseEventStep) eventIndex = i;
        }

        if (index < 0 || eventIndex < 0) return "other";

        switch (index - eventIndex)
        {
            case -2: return "pre";
            case -1: return "trigger";
            case 0: return "event";
            case 1: return "post";
            default: return "other";
        }
    }

    private static void LogTimingSummary(StudyLabRecord lab)
    {
        var slowest = lab.steps
            .Where(s => s.completed_at_ms >= 0)
            .OrderByDescending(s => s.duration_ms)
            .Take(5)
            .Select(s => $"  {s.duration_ms / 1000f,6:0.0}s  {s.step_id}");

        Debug.Log($"[Study] {lab.lab_id} finished in {(lab.ended_at_ms - lab.started_at_ms) / 60000f:0.0} min " +
                  $"({lab.steps.Count} steps). Slowest steps:\n{string.Join("\n", slowest)}");
    }
}

public interface IStudyDataSink
{
    void Write(StudySessionRecord session);
}

/// <summary>Writes one JSON file per participant session. Overwrites as the session grows.</summary>
public class LocalJsonSink : IStudyDataSink
{
    public void Write(StudySessionRecord session)
    {
        string folder = Path.Combine(Application.persistentDataPath, "StudyData");
        Directory.CreateDirectory(folder);

        string path = Path.Combine(folder, FileName(session));
        File.WriteAllText(path, JsonUtility.ToJson(session, true));
        Debug.Log($"[Study] Saved session data to {path}");
    }

    public static string FileName(StudySessionRecord session)
    {
        string stamp = session.started_at.Replace(":", "").Replace("-", "");
        if (stamp.Length > 15) stamp = stamp.Substring(0, 15);
        return $"{session.participant_id}_{stamp}.json";
    }
}

// Field names match the planned Firestore documents: participants/{id}/labs/{labId}/{steps|events|answers}.

[Serializable]
public class StudySessionRecord
{
    public string participant_id;
    public string group;
    public string build_version;
    public string started_at;
    public List<StudyLabRecord> labs = new();
    public List<StudyAnswerRecord> answers = new();
}

[Serializable]
public class StudyLabRecord
{
    public string lab_id;
    public int lab_index;
    public bool surprise_on;
    public long started_at_ms;
    public long ended_at_ms;
    public List<StudyStepRecord> steps = new();
    public List<StudyEventRecord> events = new();
}

[Serializable]
public class StudyStepRecord
{
    public int step_index;
    public string step_id;
    public string step_name;
    public string step_position;
    public long started_at_ms;
    public long completed_at_ms;
    public long duration_ms;
}

[Serializable]
public class StudyEventRecord
{
    public bool surprise_on;
    public long event_started_at_ms;
    public long event_ended_at_ms;
}

[Serializable]
public class StudyAnswerRecord
{
    public string phase;          // recall or events
    public string lab_id;
    public int lab_position;      // 1-based place of the lab in the run (odd: before item asked first)
    public string question_type;  // FR-B, FR-A, MC-B, MC-A, ORD, event_recognition, surprise_rating
    public string question;
    public string[] options;
    public int correct_index;     // -1 for the rating
    public int chosen_index;
    public bool correct;
    public bool surprise_on;
    public long response_ms;
    public string chosen_tag;          // MC: correct, same_side, boundary_swap, never_done (other_step in labs without drafted lures)
    public string free_text;           // FR: typed answer, scored 0-2 by hand with the rubric
    public string[] correct_order;     // ORD: B2, B1, A1, A2
    public string[] chosen_order;      // ORD: as the participant placed them
    public int order_positions_correct; // ORD: 0-4
    public bool order_boundary_correct; // ORD: both B steps placed before both A steps
}
