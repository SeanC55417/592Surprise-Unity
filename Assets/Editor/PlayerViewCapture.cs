using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Renders what PC_Player's camera sees at spawn in the open scene to Logs/PlayerView_&lt;scene&gt;.png (edit mode).</summary>
public static class PlayerViewCapture
{
    [MenuItem("Tools/Study/Capture Player View")]
    public static void Capture()
    {
        Camera src = null;
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c.name == "MainCamera" && c.transform.root.name == "PC_Player") src = c;
        if (src == null) { Debug.LogWarning("[PlayerView] no PC_Player/MainCamera"); return; }

        var go = new GameObject("PlayerViewCapture") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.CopyFrom(src);
        cam.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
        var rt = new RenderTexture(1280, 720, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        Directory.CreateDirectory("Logs");
        string path = $"Logs/PlayerView_{EditorSceneManager.GetActiveScene().name}.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(go);
        rt.Release();
        Debug.Log("[PlayerView] wrote " + path);
    }
}
