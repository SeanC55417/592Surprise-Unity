using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Writes Logs/ScaleReport.txt: world-space sizes of room furniture, player and props in a few scenes.</summary>
public static class ScaleReport
{
    [MenuItem("Tools/Study/Scale Report")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) return;
        var sb = new StringBuilder();
        foreach (string scene in new[] { "MttAssay", "Titration", "WaterQuality" })
        {
            EditorSceneManager.OpenScene($"Assets/Scenes/{scene}.unity");
            sb.AppendLine($"===== {scene}");
            foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                Report(sb, root, 0);
                if (root.name == "StandardLabRoom" || root.name == "RoomBuilding" || root.name.Contains("Rig") || root.name.Contains("Lab"))
                    foreach (Transform c in root.transform) Report(sb, c.gameObject, 1);
            }
            foreach (Camera cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"  camera {Path(cam.transform)} y={cam.transform.position.y:F2}");
            foreach (CharacterController cc in Object.FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"  charctrl {Path(cc.transform)} height={cc.height * cc.transform.lossyScale.y:F2} y={cc.transform.position.y:F2}");
        }
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/ScaleReport.txt", sb.ToString());
        Debug.Log("[ScaleReport] done");
    }

    private static void Report(StringBuilder sb, GameObject go, int depth)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true).Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
        if (rs.Length == 0) { sb.AppendLine($"{new string(' ', 2 + depth * 2)}{go.name} (no renderers) scale={go.transform.lossyScale}"); return; }
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        sb.AppendLine($"{new string(' ', 2 + depth * 2)}{go.name} size={b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2} min.y={b.min.y:F2} center={b.center.x:F2},{b.center.z:F2} lossyScale={go.transform.lossyScale.x:F2}");
    }

    private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
}
