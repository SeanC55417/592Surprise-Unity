using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Tools > Labs > Room Audit: writes Logs/RoomAudit.txt, one block per lab scene with what decides how the room looks
/// (room shell, floor/wall/ceiling materials, lights, render settings, probes, volumes, player camera, bench), so the
/// twelve labs can be compared line by line. Opens each scene without saving.
/// </summary>
public static class RoomAudit
{
    public static readonly string[] Labs =
    {
        "MttAssay", "Extraction", "HplcLab", "PumpStation", "WaterQuality", "OhmsLaw", "Titration",
        "BloodPressure", "GelElectrophoresis", "StreakPlate", "FlameTest",
    };

    [MenuItem("Tools/Labs/Room Audit")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) return;
        string back = EditorSceneManager.GetActiveScene().path;
        var sb = new StringBuilder();
        foreach (string lab in Labs)
        {
            EditorSceneManager.OpenScene($"Assets/Scenes/{lab}.unity", OpenSceneMode.Single);
            sb.AppendLine($"===== {lab}");
            Scene(sb);
        }
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/RoomAudit.txt", sb.ToString());
        if (!string.IsNullOrEmpty(back)) EditorSceneManager.OpenScene(back, OpenSceneMode.Single);
        Debug.Log("[RoomAudit] wrote Logs/RoomAudit.txt");
    }

    private static void Scene(StringBuilder sb)
    {
        var scene = EditorSceneManager.GetActiveScene();
        var roots = scene.GetRootGameObjects();
        sb.AppendLine($"  roots: {string.Join(" | ", roots.Select(r => r.name + (r.activeSelf ? "" : "(off)") + Size(r)))}");

        var lda = Lightmapping.lightingDataAsset;
        sb.AppendLine($"  lightmaps={LightmapSettings.lightmaps.Length} data={(lda ? AssetDatabase.GetAssetPath(lda) : "none")} " +
                      $"settings={(Lightmapping.lightingSettings ? Lightmapping.lightingSettings.name : "none")}");
        sb.AppendLine($"  render: skybox={(RenderSettings.skybox ? RenderSettings.skybox.name : "none")} ambientMode={RenderSettings.ambientMode} " +
                      $"sky={RenderSettings.ambientSkyColor} eq={RenderSettings.ambientEquatorColor} gnd={RenderSettings.ambientGroundColor} " +
                      $"ambInt={RenderSettings.ambientIntensity} fog={RenderSettings.fog} fogCol={RenderSettings.fogColor} fogMode={RenderSettings.fogMode} " +
                      $"fogD={RenderSettings.fogDensity} reflInt={RenderSettings.reflectionIntensity} sun={(RenderSettings.sun ? RenderSettings.sun.name : "none")} " +
                      $"subtractive={RenderSettings.subtractiveShadowColor}");

        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID).OrderBy(l => Path(l.transform)))
            sb.AppendLine($"  light {Path(l.transform)} on={l.isActiveAndEnabled} {l.type} {l.lightmapBakeType} I={l.intensity:F2} col={Col(l.color)} " +
                          $"T={(l.useColorTemperature ? l.colorTemperature.ToString("F0") : "-")} sh={l.shadows} rng={l.range:F1} " +
                          $"pos={l.transform.position.ToString("F1")} rot={l.transform.eulerAngles.ToString("F0")}");

        foreach (ReflectionProbe p in Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID))
            sb.AppendLine($"  probe {Path(p.transform)} {p.mode} I={p.intensity:F2} box={p.boxProjection} size={p.size.ToString("F1")} at {p.transform.position.ToString("F1")} baked={(p.bakedTexture ? p.bakedTexture.name : "-")}");

        foreach (Volume v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID))
            sb.AppendLine($"  volume {Path(v.transform)} on={v.isActiveAndEnabled} global={v.isGlobal} w={v.weight} profile={(v.sharedProfile ? v.sharedProfile.name : "none")} " +
                          $"[{(v.sharedProfile ? string.Join(",", v.sharedProfile.components.Where(c => c.active).Select(c => c.GetType().Name)) : "")}]");

        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID))
        {
            var d = c.GetUniversalAdditionalCameraData();
            sb.AppendLine($"  camera {Path(c.transform)} on={c.isActiveAndEnabled} fov={c.fieldOfView:F0} near={c.nearClipPlane} far={c.farClipPlane} clear={c.clearFlags} bg={Col(c.backgroundColor)} " +
                          $"post={(d ? d.renderPostProcessing : false)} aa={(d ? d.antialiasing.ToString() : "-")} pos={c.transform.position.ToString("F2")} rot={c.transform.eulerAngles.ToString("F0")}");
        }

        // Room surfaces: the biggest renderers by name, and every material they use.
        var named = new[] { "Floor", "Ceiling", "Interior_Walls", "Interior_Back_Wall", "Interior_Back_Window", "Wall_Outer_Front" };
        foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID)
                     .Where(r => named.Contains(r.name) || r.bounds.size.x * r.bounds.size.z > 60f || r.bounds.size.y * Mathf.Max(r.bounds.size.x, r.bounds.size.z) > 40f)
                     .OrderBy(r => Path(r.transform)))
            sb.AppendLine($"  surface {Path(r.transform)} on={r.enabled && r.gameObject.activeInHierarchy} size={r.bounds.size.ToString("F1")} min.y={r.bounds.min.y:F2} " +
                          $"lm={r.lightmapIndex} mats=[{string.Join(", ", r.sharedMaterials.Select(m => m ? m.name : "NULL"))}]");

        // Benches and tables.
        foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID)
                     .Where(r => r.name.StartsWith("LabTable") || r.name == "Bench" || r.transform.parent && r.transform.parent.name.StartsWith("LabTable"))
                     .OrderBy(r => Path(r.transform)))
            sb.AppendLine($"  bench {Path(r.transform)} size={r.bounds.size.ToString("F2")} top={r.bounds.max.y:F2} at={r.bounds.center.ToString("F1")} " +
                          $"mats=[{string.Join(", ", r.sharedMaterials.Select(m => m ? m.name : "NULL"))}]");

        GameObject player = roots.FirstOrDefault(r => r.name.Contains("PC_Player"));
        if (player) sb.AppendLine($"  player at {player.transform.position.ToString("F2")} rotY={player.transform.eulerAngles.y:F0}");
    }

    /// <summary>Tools > Labs > Room Views: a top-down plan (ceilings hidden) and a wide eye-level view from behind the
    /// player's spawn, per lab, to Logs/RoomView_&lt;lab&gt;_top.png and _wide.png. Opens each scene without saving.</summary>
    [MenuItem("Tools/Labs/Room Views")]
    public static void Views()
    {
        if (EditorApplication.isPlaying) return;
        string back = EditorSceneManager.GetActiveScene().path;
        foreach (string lab in Labs)
        {
            var scene = EditorSceneManager.OpenScene($"Assets/Scenes/{lab}.unity", OpenSceneMode.Single);
            Renderer shell = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Renderer>(false))
                .Where(r => r.name == "Interior_Walls" && r.enabled).OrderByDescending(r => r.bounds.size.x * r.bounds.size.z).FirstOrDefault();
            if (shell == null) continue;
            Bounds room = shell.bounds;
            GameObject player = scene.GetRootGameObjects().FirstOrDefault(r => r.name.Contains("PC_Player"));
            Vector3 eye = player ? player.transform.position + Vector3.up * 1.25f : room.center;
            Vector3 fwd = player ? player.transform.forward : Vector3.forward;

            var go = new GameObject("RoomViewCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 200f;

            // Wide, from 2 m behind the spawn.
            cam.fieldOfView = 75f; cam.aspect = 16f / 9f;
            cam.transform.SetPositionAndRotation(eye - fwd * 2f + Vector3.up * 0.5f, Quaternion.LookRotation(fwd + Vector3.down * 0.25f));
            Shot(cam, 1600, 900, $"Logs/RoomView_{lab}_wide.png");

            // Plan, ceilings off.
            var hidden = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Renderer>(false))
                .Where(r => r.enabled && (r.name.StartsWith("Ceiling") || r.bounds.min.y > room.min.y + 4.2f || r.name == "Interior_Walls" || r.name.Contains("Glass"))).ToList();
            foreach (Renderer r in hidden) r.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = room.extents.z * 1.05f;
            cam.aspect = room.size.x / room.size.z;
            cam.transform.SetPositionAndRotation(room.center + Vector3.up * 30f, Quaternion.Euler(90f, 0f, 0f));
            Shot(cam, Mathf.RoundToInt(900 * cam.aspect), 900, $"Logs/RoomView_{lab}_top.png");
            foreach (Renderer r in hidden) r.enabled = true;
            Object.DestroyImmediate(go);
        }
        if (!string.IsNullOrEmpty(back)) EditorSceneManager.OpenScene(back, OpenSceneMode.Single);
        Debug.Log("[RoomAudit] room views written to Logs");
    }

    private static void Shot(Camera cam, int w, int h, string path)
    {
        var rt = new RenderTexture(w, h, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
    }

    private static string Size(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return "";
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return $"[{b.size.x:F0}x{b.size.y:F0}x{b.size.z:F0}@{b.center.x:F0},{b.center.z:F0}]";
    }

    private static string Col(Color c) => $"({c.r:F2},{c.g:F2},{c.b:F2})";
    private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
}
