using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// The lab room's window frame (Interior_Back_Window) lost its material when the room came over from another project and
/// draws magenta. Some scenes already use the floor material on it; this gives it that material in every scene under
/// Assets/Scenes where it has none. Logs to Logs/FixWindowFrame.txt.
/// </summary>
public static class FixWindowFrameMaterial
{
    private const string FloorMat = "Assets/Models/Lab_Environment/Materials/Floor/LabScenery_floor/m_lab_floor.mat";

    [MenuItem("Tools/Lab Menu/Fix Window Frame Material")]
    public static void Run()
    {
        if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var floor = AssetDatabase.LoadAssetAtPath<Material>(FloorMat);
        if (floor == null) { Debug.LogError("[WindowFrame] no " + FloorMat); return; }
        string start = EditorSceneManager.GetActiveScene().path;
        var log = new System.Text.StringBuilder();
        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            int fixedCount = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Interior_Back_Window"))
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] == null || mats[i].shader == null || mats[i].shader.name == "Hidden/InternalErrorShader")
                    { mats[i] = floor; changed = true; }
                if (!changed) continue;
                Undo.RecordObject(r, "Fix window frame material");
                r.sharedMaterials = mats;
                fixedCount++;
            }
            if (fixedCount > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            log.AppendLine($"{path}: fixed {fixedCount}");
        }
        if (!string.IsNullOrEmpty(start)) EditorSceneManager.OpenScene(start, OpenSceneMode.Single);
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/FixWindowFrame.txt", log.ToString());
        Debug.Log("[WindowFrame] done\n" + log);
    }
}
