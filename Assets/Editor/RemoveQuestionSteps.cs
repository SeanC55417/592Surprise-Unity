using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// The original labs had quiz steps (QuestionStep) that showed a question card on the floating panel. On PC the
/// panel is now a caption at the bottom of the screen, which has no room for a quiz, and study runs skipped them
/// anyway, so Sean asked for them out of HPLC and Extraction (2026-12-13); MttAssay's one goes too. The study's
/// question banks never listed them. Tools > Labs > Remove Quiz Steps (original labs). Safe to run again.
/// </summary>
public static class RemoveQuestionSteps
{
    [MenuItem("Tools/Labs/Remove Quiz Steps (original labs)")]
    public static void Run()
    {
        var log = new System.Text.StringBuilder();
        foreach (string scene in new[] { "HplcLab", "Extraction", "MttAssay" })
        {
            var s = EditorSceneManager.OpenScene($"Assets/Scenes/{scene}.unity", OpenSceneMode.Single);
            var quiz = s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<QuestionStep>(true)).ToList();
            if (quiz.Count == 0) { log.AppendLine($"{scene}: no quiz steps"); continue; }
            foreach (SceneSequenceManager seq in s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SceneSequenceManager>(true)))
            {
                var so = new SerializedObject(seq);
                foreach (string listName in new[] { "steps", "devStepsAutoComplete" })
                {
                    SerializedProperty list = so.FindProperty(listName);
                    if (list == null) continue;
                    for (int i = list.arraySize - 1; i >= 0; i--)
                        if (list.GetArrayElementAtIndex(i).objectReferenceValue is QuestionStep st && quiz.Contains(st))
                        {
                            list.GetArrayElementAtIndex(i).objectReferenceValue = null;
                            list.DeleteArrayElementAtIndex(i);
                        }
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (QuestionStep st in quiz)
            {
                // A quiz step that also holds other steps under it keeps its object; only the quiz component goes.
                bool holdsOthers = st.GetComponentsInChildren<SequenceStep>(true).Any(o => o != st);
                log.AppendLine($"{scene}: removed {st.name}{(holdsOthers ? " (component only)" : "")}");
                if (holdsOthers) Object.DestroyImmediate(st);
                else Object.DestroyImmediate(st.gameObject);
            }
            EditorSceneManager.MarkSceneDirty(s);
            EditorSceneManager.SaveScene(s);
        }
        System.IO.File.AppendAllText("Logs/RemoveQuestionSteps.txt", log.ToString());
        Debug.Log(log.ToString());
    }
}
