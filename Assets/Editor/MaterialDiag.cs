using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Writes Logs/MaterialDiag.txt: every renderer under LabRoom / LabRoom 1 in the open scene with its materials and shaders.</summary>
public static class MaterialDiag
{
    [MenuItem("Tools/Study/Material Diagnostics")]
    public static void Run()
    {
        var sb = new StringBuilder();
        sb.AppendLine("scene " + EditorSceneManager.GetActiveScene().path);
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (!root.name.StartsWith("LabRoom")) continue;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                sb.Append($"{root.name}/{r.name}: ");
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) sb.Append($"mesh {AssetDatabase.GetAssetPath(mf.sharedMesh)}:{mf.sharedMesh.name} ");
                foreach (Material m in r.sharedMaterials)
                    sb.Append(m == null ? "[NULL] " : $"[{m.name} | {m.shader.name} | {AssetDatabase.GetAssetPath(m)}] ");
                sb.AppendLine();
            }
        }
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/MaterialDiag.txt", sb.ToString());
        Debug.Log("[MaterialDiag] done");
    }
}
