using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Extraction and HPLC opened with a HERBAL_LAB step, "Complete Rise Module", that sent the player to a website
/// (herbal-uri.web.app) to finish an e-learning module before the lab. Sean asked for it out of the original rooms
/// (2026-12-13). Tools > Labs > Remove Rise Module Steps deletes that step and drops it from the sequence list.
/// MttAssay never had one. Safe to run again.
/// </summary>
public static class RemoveRiseSteps
{
    [MenuItem("Tools/Labs/Remove Rise Module Steps (original labs)")]
    public static void Run()
    {
        var log = new System.Text.StringBuilder();
        foreach (string scene in new[] { "Extraction", "HplcLab", "MttAssay" })
        {
            var s = EditorSceneManager.OpenScene($"Assets/Scenes/{scene}.unity", OpenSceneMode.Single);
            var rise = s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SequenceStep>(true))
                .Where(st => st.SequenceStepName == "Complete Rise Module" || st.name.Contains("GoToRise")).ToList();
            if (rise.Count == 0) { log.AppendLine($"{scene}: no Rise step"); continue; }
            foreach (SceneSequenceManager seq in s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SceneSequenceManager>(true)))
            {
                var so = new SerializedObject(seq);
                foreach (string listName in new[] { "steps", "devStepsAutoComplete" })
                {
                    SerializedProperty list = so.FindProperty(listName);
                    if (list == null) continue;
                    for (int i = list.arraySize - 1; i >= 0; i--)
                        if (list.GetArrayElementAtIndex(i).objectReferenceValue is SequenceStep st && rise.Contains(st))
                        {
                            list.GetArrayElementAtIndex(i).objectReferenceValue = null;
                            list.DeleteArrayElementAtIndex(i);
                        }
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (SequenceStep st in rise)
            {
                log.AppendLine($"{scene}: removed {st.name}");
                Object.DestroyImmediate(st.gameObject);
            }
            EditorSceneManager.MarkSceneDirty(s);
            EditorSceneManager.SaveScene(s);
        }
        System.IO.File.AppendAllText("Logs/RemoveRiseSteps.txt", log.ToString());
        Debug.Log(log.ToString());
    }
}
