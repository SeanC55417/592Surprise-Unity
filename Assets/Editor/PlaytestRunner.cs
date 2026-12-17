using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Runs PlaytestDriver over lab scenes: Tools > Study > Playtest. Each queued entry opens its scene, enters play mode,
/// lets the driver play it like a person, writes Logs/Playtest_&lt;scene&gt;_p&lt;pass&gt;.txt and moves on.
/// A one-line result per run is appended to Logs/Playtest_Summary.txt.
/// </summary>
[InitializeOnLoad]
public static class PlaytestRunner
{
    private const string QueueKey = "PlaytestRunner.Queue";
    private const string DoneKey = "PlaytestRunner.Done";

    public static readonly string[] Labs =
    {
        "PumpStation", "Titration", "WaterQuality", "OhmsLaw", "BloodPressure", "GelElectrophoresis", "StreakPlate",
        "FlameTest", "Extraction", "HplcLab", "MttAssay",
    };

    static PlaytestRunner()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        // A script reload between runs drops the pending delayCall; pick the queue up again.
        if (!EditorApplication.isPlayingOrWillChangePlaymode && Queue.Count > 0 && !File.Exists(RequestFile))
            ScheduleNext();
        EditorApplication.update += CheckRequestFile;
    }

    /// <summary>
    /// Runs can also be asked for without the menu: write "Scene:pass" entries (one per line, or "kit", "original", "all")
    /// to Logs/Playtest_Request.txt. The editor picks the file up when it is idle and deletes it.
    /// </summary>
    private const string RequestFile = "Logs/Playtest_Request.txt";
    private static double _nextRequestCheck;

    // delayCall sometimes never fires while the editor sits in the background, so the next run is started from update.
    private static double _nextAt = -1;
    private static void ScheduleNext() => _nextAt = EditorApplication.timeSinceStartup + 2.0;

    // delayCall did not fire for a run that ended while the editor was in the background (Unity sat in play mode
    // for 35 min after Extraction); exit from update as well.
    private static double _exitAt = -1;

    private static void CheckRequestFile()
    {
        if (_exitAt > 0 && EditorApplication.timeSinceStartup >= _exitAt)
        {
            _exitAt = -1;
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            return;
        }
        if (_nextAt > 0 && EditorApplication.timeSinceStartup >= _nextAt && !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && !EditorApplication.isUpdating)
        {
            _nextAt = -1;
            Next();
            return;
        }
        if (EditorApplication.timeSinceStartup < _nextRequestCheck) return;
        _nextRequestCheck = EditorApplication.timeSinceStartup + 5.0;
        // A request replaces whatever queue is left (one left behind by a run that never returned to edit mode).
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        if (!File.Exists(RequestFile)) return;
        string[] lines = File.ReadAllLines(RequestFile).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        File.Delete(RequestFile);
        var entries = new List<string>();
        foreach (string l in lines)
        {
            // "menu:Tools/Labs/..." runs an editor menu item (headless; menu clicks fail while Unity is in the background).
            if (l.StartsWith("menu:"))
            {
                bool ran = EditorApplication.ExecuteMenuItem(l.Substring(5));
                File.AppendAllText("Logs/Playtest_Summary.txt", $"{l}: {(ran ? "ran" : "not found")}\n");
                continue;
            }
            switch (l.ToLowerInvariant())
            {
                case "all": entries.AddRange(Labs.SelectMany(x => new[] { $"{x}:1", $"{x}:2" })); break;
                case "kit": entries.AddRange(Labs.Take(8).SelectMany(x => new[] { $"{x}:1", $"{x}:2" })); break;
                case "original": entries.AddRange(Labs.Skip(8).SelectMany(x => new[] { $"{x}:1", $"{x}:2" })); break;
                default: entries.Add(l.Contains(':') ? l : $"{l}:1"); break;
            }
        }
        if (entries.Count > 0) Start(entries.ToArray());
    }

    [MenuItem("Tools/Study/Playtest/All Labs, Both Passes")]
    private static void AllBoth() => Start(Labs.SelectMany(l => new[] { $"{l}:1", $"{l}:2" }).ToArray());

    [MenuItem("Tools/Study/Playtest/All Labs, Pass 1 (careful)")]
    private static void AllPass1() => Start(Labs.Select(l => $"{l}:1").ToArray());

    [MenuItem("Tools/Study/Playtest/All Labs, Pass 2 (clumsy)")]
    private static void AllPass2() => Start(Labs.Select(l => $"{l}:2").ToArray());

    [MenuItem("Tools/Study/Playtest/Kit Labs, Both Passes")]
    private static void KitBoth() => Start(Labs.Take(8).SelectMany(l => new[] { $"{l}:1", $"{l}:2" }).ToArray());

    [MenuItem("Tools/Study/Playtest/Original Labs, Both Passes")]
    private static void OriginalBoth() => Start(Labs.Skip(8).SelectMany(l => new[] { $"{l}:1", $"{l}:2" }).ToArray());

    [MenuItem("Tools/Study/Playtest/Open Scene, Pass 1")]
    private static void OpenPass1() => Start($"{EditorSceneManager.GetActiveScene().name}:1");

    [MenuItem("Tools/Study/Playtest/Open Scene, Pass 2")]
    private static void OpenPass2() => Start($"{EditorSceneManager.GetActiveScene().name}:2");

    [MenuItem("Tools/Study/Playtest/Resume Queue")]
    private static void Resume()
    {
        if (EditorApplication.isPlaying || Queue.Count == 0) return;
        SessionState.SetBool(DoneKey, false);
        Next();
    }

    [MenuItem("Tools/Study/Playtest/Stop After This Run")]
    private static void StopQueue()
    {
        List<string> q = Queue;
        Queue = q.Take(1).ToList();
    }

    /// <summary>Entries are "Scene:pass". Also callable from other editor code.</summary>
    public static void Start(params string[] entries)
    {
        if (EditorApplication.isPlaying) return;
        Queue = entries.ToList();
        // A script reload in the middle of a run kills the playtester; hold recompiles until each run has ended.
        const string pref = "ScriptCompilationDuringPlay";
        if (!SessionState.GetBool("Playtest.PrefSaved", false))
        {
            SessionState.SetInt("Playtest.PrefOld", EditorPrefs.GetInt(pref, 0));
            SessionState.SetBool("Playtest.PrefSaved", true);
        }
        EditorPrefs.SetInt(pref, 1); // Recompile After Finished Playing
        Directory.CreateDirectory("Logs");
        File.AppendAllText("Logs/Playtest_Summary.txt", $"\n=== {System.DateTime.Now}: {string.Join(", ", entries)}\n");
        Next();
    }

    private static List<string> Queue
    {
        get => SessionState.GetString(QueueKey, "").Split('|').Where(s => s.Length > 0).ToList();
        set => SessionState.SetString(QueueKey, string.Join("|", value));
    }

    private static void Next()
    {
        List<string> q = Queue;
        if (q.Count == 0) return;
        string scene = q[0].Split(':')[0];
        string path = $"Assets/Scenes/{scene}.unity";
        if (!File.Exists(path))
        {
            File.AppendAllText("Logs/Playtest_Summary.txt", $"{q[0]}: scene not found\n");
            q.RemoveAt(0);
            Queue = q;
            Next();
            return;
        }
        // Never save: the driver must not leave edits in a scene.
        if (Enumerable.Range(0, EditorSceneManager.sceneCount).Any(i => EditorSceneManager.GetSceneAt(i).isDirty))
        {
            File.AppendAllText("Logs/Playtest_Summary.txt", "Paused for unsaved scene edits.\n");
            return;
        }
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }

    private static void OnPlayMode(PlayModeStateChange change)
    {
        List<string> q = Queue;
        if (q.Count == 0) return;
        if (change == PlayModeStateChange.EnteredPlayMode)
        {
            string[] parts = q[0].Split(':');
            StudyLogger.Sink = null; // Keep simulated sessions out of participant data.
            PlaytestDriver.Pass = parts.Length > 1 && int.TryParse(parts[1], out int p) ? p : 1;
            PlaytestDriver.Finished = OnDriverFinished;
            var go = new GameObject("PlaytestDriver");
            go.AddComponent<PlaytestDriver>();
        }
        else if (change == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(DoneKey, false))
        {
            SessionState.SetBool(DoneKey, false);
            q.RemoveAt(0);
            Queue = q;
            if (q.Count > 0) ScheduleNext();
            else
            {
                File.AppendAllText("Logs/Playtest_Summary.txt", "=== queue finished\n");
                if (SessionState.GetBool("Playtest.PrefSaved", false))
                {
                    EditorPrefs.SetInt("ScriptCompilationDuringPlay", SessionState.GetInt("Playtest.PrefOld", 0));
                    SessionState.SetBool("Playtest.PrefSaved", false);
                }
            }
        }
    }

    private static void OnDriverFinished(PlaytestDriver d)
    {
        List<string> q = Queue;
        string entry = q.Count > 0 ? q[0] : "?";
        string[] parts = entry.Split(':');
        string file = $"Logs/Playtest_{parts[0]}_p{(parts.Length > 1 ? parts[1] : "1")}.txt";
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(d.Log.ToString());
        sb.AppendLine("FINDINGS:");
        foreach (string f in d.Findings) sb.AppendLine("  - " + f);
        sb.AppendLine("ERRORS:");
        foreach (string e in d.Errors) sb.AppendLine("  - " + e);
        File.WriteAllText(file, sb.ToString());
        File.AppendAllText("Logs/Playtest_Summary.txt",
            $"{entry}: {d.EndReason}, {d.Seconds:0}s, by player {d.StepsByPlayer}, auto {d.StepsAuto}, forced {d.StepsForced}, " +
            $"findings {d.Findings.Count}, errors {d.Errors.Count}\n");
        SessionState.SetBool(DoneKey, true);
        _exitAt = EditorApplication.timeSinceStartup + 0.5;
    }
}
