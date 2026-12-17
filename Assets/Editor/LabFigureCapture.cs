using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Renders a framed picture of each lab's workstation for paper figures and the Menu's lab cards.
/// The camera looks at the cluster of grabbable props (plus the bench under them) from the side the player
/// walks up from, 30 degrees down, with the garden loaded behind the windows like at runtime.
/// Tools > Study > Capture Lab Figures writes Figures/&lt;Scene&gt;.png (2560x1440) at the project root.
/// </summary>
public static class LabFigureCapture
{
    public const string FigureFolder = "Figures";
    private const string GardenScenePath = "Assets/Scenes/Bkg_Garden.unity";

    [MenuItem("Tools/Study/Capture Lab Figures (all labs)")]
    public static void CaptureAllFigures()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        foreach (string scene in AllLabScenes())
            Capture(scene, 2560, 1440, $"{FigureFolder}/{scene}.png");
        Debug.Log($"[LabFigure] wrote {AllLabScenes().Count} figures to {Path.GetFullPath(FigureFolder)}");
    }

    /// <summary>Headless: -batchmode -executeMethod LabFigureCapture.CaptureAllFromCommandLine (figures, then the Menu).</summary>
    public static void CaptureAllFromCommandLine()
    {
        foreach (string scene in AllLabScenes())
            Capture(scene, 2560, 1440, $"{FigureFolder}/{scene}.png");
        LabMenuBuilder.BuildFromCommandLine();
    }

    [MenuItem("Tools/Study/Capture Lab Figure (open scene)")]
    public static void CaptureOpen()
    {
        string scene = SceneManager.GetActiveScene().name;
        Capture(scene, 2560, 1440, $"{FigureFolder}/{scene}.png", openScene: false);
    }

    /// <summary>Hand-framed figure: renders what the Scene view camera shows now, to Figures/&lt;Scene&gt;.png.</summary>
    [MenuItem("Tools/Study/Capture Lab Figure From Scene View")]
    public static void CaptureSceneView()
    {
        SceneView view = SceneView.lastActiveSceneView;
        if (view == null) { Debug.LogWarning("[LabFigure] no Scene view open"); return; }
        string path = $"{FigureFolder}/{SceneManager.GetActiveScene().name}.png";
        var go = new GameObject("LabFigureCamera") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.CopyFrom(view.camera);
        cam.enabled = false;
        cam.aspect = 16f / 9f;
        Render(cam, 2560, 1440, path);
        Object.DestroyImmediate(go);
        Debug.Log("[LabFigure] wrote " + path + " from the Scene view");
    }

    /// <summary>The 12 labs in StudyConfig order.</summary>
    public static List<(string scene, string title)> AllLabs()
    {
        var config = Resources.Load<StudyConfig>("StudyConfig");
        if (config != null && config.labs != null && config.labs.Count > 0)
            return config.labs.Select(l => (l.sceneName, string.IsNullOrEmpty(l.displayName) ? l.sceneName : l.displayName)).ToList();
        return new List<(string, string)> { ("HplcLab", "HPLC"), ("Extraction", "Plant Extraction"), ("MttAssay", "MTT Assay") };
    }

    private static List<string> AllLabScenes() => AllLabs().Select(l => l.scene).ToList();

    public static bool Capture(string sceneName, int width, int height, string path, bool openScene = true)
    {
        Scene scene = openScene
            ? EditorSceneManager.OpenScene($"Assets/Scenes/{sceneName}.unity", OpenSceneMode.Single)
            : SceneManager.GetActiveScene();
        Scene garden = default;
        if (File.Exists(GardenScenePath) && !SceneManager.GetSceneByPath(GardenScenePath).isLoaded)
            garden = EditorSceneManager.OpenScene(GardenScenePath, OpenSceneMode.Additive);

        try
        {
            Camera player = PlayerCamera(scene);
            if (!FrameStation(scene, out Bounds focus, out List<(Bounds b, Transform t)> props))
            {
                Debug.LogWarning($"[LabFigure] {sceneName}: no grabbable props found; nothing captured.");
                return false;
            }

            var go = new GameObject("LabFigureCamera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            if (player != null) cam.CopyFrom(player);
            cam.enabled = false;
            cam.targetTexture = null;
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 500f;
            cam.aspect = (float)width / height;

            Vector3 playerDir = player != null ? focus.center - player.transform.position : Vector3.forward;
            playerDir.y = 0f;
            playerDir = playerDir.sqrMagnitude < 0.01f ? Vector3.forward : playerDir.normalized;
            List<GameObject> blockers = AddBlockers(scene, props);
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            Physics.SyncTransforms();
            float best = float.MinValue;
            Vector3 bestPos = default;
            Quaternion bestRot = default;
            for (int yaw = 0; yaw < 360; yaw += 20)
            foreach (float pitch in new[] { 32f, 45f })
            {
                Vector3 flat = Quaternion.AngleAxis(yaw, Vector3.up) * playerDir;
                Quaternion rot = Quaternion.LookRotation(Quaternion.AngleAxis(pitch, Vector3.Cross(Vector3.up, flat)) * flat, Vector3.up);
                Vector3 pos = focus.center - rot * Vector3.forward * FitDistance(cam, rot, focus);
                float score = props.Count(pr => Visible(pos, pr.b)) * 2f
                    + Vector3.Dot(flat, playerDir) * 1.5f
                    - (pitch > 40f ? 0.5f : 0f);
                if (score > best) { best = score; bestPos = pos; bestRot = rot; }
            }
            int visible = props.Count(pr => Visible(bestPos, pr.b));
            Physics.queriesHitBackfaces = backfaces;
            foreach (GameObject b in blockers) Object.DestroyImmediate(b);
            Debug.Log($"[LabFigure] {sceneName}: {visible} of {props.Count} key objects in clear view ({string.Join(", ", props.Select(pr => pr.t.name))})");
            if (visible == 0 && player != null)
            {
                // Nothing in view from any orbit position (props inside a hood or a closed room shell): use what the
                // participant sees, from their start position, turned to the workstation.
                Vector3 eye = player.transform.position;
                bestRot = Quaternion.LookRotation(focus.center - eye, Vector3.up);
                cam.fieldOfView = Mathf.Clamp(2f * Mathf.Atan(focus.extents.magnitude / Vector3.Distance(eye, focus.center)) * Mathf.Rad2Deg * 1.2f, 30f, 60f);
                bestPos = eye;
                Debug.Log($"[LabFigure] {sceneName}: no clear orbit view; using the player's start view (fov {cam.fieldOfView:0}).");
            }
            cam.transform.SetPositionAndRotation(bestPos, bestRot);

            var data = go.GetComponent<UniversalAdditionalCameraData>() ?? go.AddComponent<UniversalAdditionalCameraData>();
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;

            Render(cam, width, height, path);
            Object.DestroyImmediate(go);
            Debug.Log($"[LabFigure] {sceneName}: wrote {path} (focus {focus.center}, size {focus.size})");
            return true;
        }
        finally
        {
            if (garden.IsValid()) EditorSceneManager.CloseScene(garden, true);
        }
    }

    private static void Render(Camera cam, int width, int height, string path)
    {
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        try
        {
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
        finally
        {
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }

    private static Camera PlayerCamera(Scene scene)
    {
        Camera fallback = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        foreach (Camera c in root.GetComponentsInChildren<Camera>(true))
        {
            if (c.targetTexture != null) continue;
            if (root.name.Contains("PC_Player")) return c;
            if (fallback == null || c.CompareTag("MainCamera")) fallback = c;
        }
        return fallback;
    }

    /// <summary>Bounds of the props the participant works with: the dense cluster of grabbables around their median,
    /// plus the top of any bench they sit on.</summary>
    private static bool FrameStation(Scene scene, out Bounds focus, out List<(Bounds b, Transform t)> props)
    {
        focus = default;
        props = scene.GetRootGameObjects()
            .SelectMany(r => r.GetComponentsInChildren<GrabbableObject>(false))
            .Select(g => (t: g.transform, rs: g.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled).ToArray()))
            .Where(x => x.rs.Length > 0)
            .Select(x => { Bounds b = x.rs[0].bounds; foreach (Renderer r in x.rs) b.Encapsulate(r.bounds); return (b, x.t); })
            .Where(x => x.b.size.magnitude < 3f)
            .ToList();
        // Anchor on the lab's surprise object(s) from StudyConfig when there are any: the key equipment.
        var anchors = SurpriseTargets(scene);
        if (anchors.Count > 1) anchors = anchors.Where(a => Vector3.Distance(a.b.center, anchors[0].b.center) < 2.5f).ToList();
        if (props.Count == 0 && anchors.Count == 0) return false;

        var all = props;
        Vector3 median = anchors.Count > 0 ? Centre(anchors.Select(a => a.b))
            : new Vector3(Median(all.Select(x => x.b.center.x)), Median(all.Select(x => x.b.center.y)), Median(all.Select(x => x.b.center.z)));
        float reach = anchors.Count > 0 ? 2.2f : 3.2f;
        props = all.Where(x => Vector3.Distance(x.b.center, median) < reach).Concat(anchors).ToList();
        if (props.Count == 0) props = all;
        focus = props[0].b;
        foreach (var x in props) focus.Encapsulate(x.b);

        foreach (Transform t in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(false)))
        {
            if (t.name != "Bench") continue;
            Renderer[] rs = t.GetComponentsInChildren<Renderer>(false);
            if (rs.Length == 0) continue;
            Bounds bench = rs[0].bounds;
            foreach (Renderer r in rs) bench.Encapsulate(r.bounds);
            if (!bench.Intersects(new Bounds(focus.center, focus.size + Vector3.one))) continue;
            var top = new Bounds();
            top.SetMinMax(new Vector3(bench.min.x, bench.max.y - 0.12f, bench.min.z), bench.max);
            focus.Encapsulate(top);
        }
        return true;
    }

    /// <summary>Distance at which every corner of the focus box fits the camera's view, with a small margin.</summary>
    private static float FitDistance(Camera cam, Quaternion rot, Bounds focus)
    {
        float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * cam.aspect;
        float d = 0.5f;
        Quaternion inv = Quaternion.Inverse(rot);
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
            Vector3 v = inv * Vector3.Scale(c, focus.extents);
            d = Mathf.Max(d, Mathf.Abs(v.x) / tanH - v.z, Mathf.Abs(v.y) / tanV - v.z);
        }
        return d * 1.15f;
    }

    private const int BlockerLayer = 31;
    private const int BlockerMask = 1 << BlockerLayer;

    /// <summary>Temporary mesh colliders (hidden, layer 31) on every mesh except the props, so line casts see
    /// walls, cabinets and equipment that have no collider of their own.</summary>
    private static List<GameObject> AddBlockers(Scene scene, List<(Bounds b, Transform t)> props)
    {
        var list = new List<GameObject>();
        foreach (MeshFilter mf in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshFilter>(false)))
        {
            if (mf.sharedMesh == null || props.Any(p => mf.transform.IsChildOf(p.t))) continue;
            if (mf.GetComponent<Renderer>() is not Renderer r || !r.enabled) continue;
            if (r.sharedMaterials.Any(m => m != null && m.renderQueue >= 2900)) continue; // glass doesn't hide anything
            var go = new GameObject(mf.name) { hideFlags = HideFlags.HideAndDontSave, layer = BlockerLayer };
            go.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
            go.transform.localScale = mf.transform.lossyScale;
            go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            list.Add(go);
        }
        return list;
    }

    /// <summary>Nothing between the camera and the point, except the surface the point sits in.</summary>
    private static bool Visible(Vector3 from, Bounds prop)
    {
        Bounds near = prop;
        near.Expand(0.3f);
        return !Physics.RaycastAll(from, prop.center - from, Vector3.Distance(from, prop.center), BlockerMask, QueryTriggerInteraction.Collide)
            .Any(h => !near.Contains(h.point));
    }

    // Equipment to frame instead of the surprise object where that one is shut away (HPLC solvents sit in a cabinet).
    private static readonly Dictionary<string, string> ExtraAnchors = new()
    {
        { "HplcLab", "Hplc Table" },
    };

    private static List<(Bounds b, Transform t)> SurpriseTargets(Scene scene)
    {
        var list = new List<(Bounds, Transform)>();
        StudyLab lab = Resources.Load<StudyConfig>("StudyConfig")?.labs.Find(l => l.sceneName == scene.name);
        if (lab == null || string.IsNullOrEmpty(lab.surpriseTargetName)) return list;
        var order = lab.surpriseTargetName.Split(',').Select(n => n.Trim()).ToList();
        if (ExtraAnchors.TryGetValue(scene.name, out string extra)) order.Insert(0, extra); // framed first
        var names = order.ToHashSet();
        foreach (Transform t in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(false)))
        {
            if (!names.Contains(t.name)) continue;
            Renderer[] rs = t.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled).ToArray();
            if (rs.Length == 0) continue;
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            if (b.size.magnitude < 6f) list.Add((b, t));
            else Debug.Log($"[LabFigure] {scene.name}: anchor {t.name} skipped, size {b.size}");
        }
        // The first name in StudyConfig is the main surprise object; frame around it.
        return list.OrderBy(a => order.IndexOf(a.Item2.name)).ToList();
    }

    private static Vector3 Centre(IEnumerable<Bounds> bs)
    {
        Bounds all = bs.First();
        foreach (Bounds b in bs) all.Encapsulate(b);
        return all.center;
    }

    private static float Median(IEnumerable<float> values)
    {
        float[] v = values.OrderBy(x => x).ToArray();
        return v[v.Length / 2];
    }
}
