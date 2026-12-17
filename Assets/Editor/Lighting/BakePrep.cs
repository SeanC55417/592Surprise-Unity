using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Gets the study scenes ready for a light bake (it does not bake). Per scene:
///  - Renderers that never move become static (Contribute GI, batching, occlusion, reflection probe). Anything that
///    can move, animate, be grabbed, be switched on or off, or is a surprise target stays dynamic and is lit by light
///    probes. Tiny static props contribute to GI but take their light from probes, so they don't waste lightmap space.
///  - Lightmap UVs: a model whose import has no good second UV set gets "Generate Lightmap UVs" turned on. A mesh whose
///    lightmap UVs still overlap (or that has no importer to fix it) falls back to light probes and is listed in the
///    report as one to unwrap by hand.
///  - Lights: lights on moving or toggled objects stay Realtime, the rest are Baked. Reflection probes are Baked.
///  - A light probe group around the work area (fine grid) and the room (coarse grid), rebuilt each run.
///  - The shared lab lighting settings asset (Assets/Settings/Lighting/LabBake.lighting) is assigned.
/// Builders call PrepareScene before they save, so a rebuilt lab stays ready. Report: Logs/BakePrep.txt.
/// Menu: Tools > Lighting.
/// </summary>
public static class BakePrep
{
    public const string SettingsPath = "Assets/Settings/Lighting/LabBake.lighting";
    private const string ProbeRootName = "BakePrep_LightProbes";
    private const string ReportPath = "Logs/BakePrep.txt";

    /// <summary>Scenes with geometry to bake.</summary>
    public static readonly string[] BakeScenes =
    {
        "Extraction", "HplcLab", "MttAssay", "PumpStation", "WaterQuality", "OhmsLaw", "BloodPressure",
        "Titration", "FlameTest", "GelElectrophoresis", "StreakPlate", "PracticeRoom",
    };

    /// <summary>Screen-only scenes: nothing to bake, they only get their lights checked.</summary>
    public static readonly string[] ScreenScenes = { "Menu", "Assessment", "End" };

    // Renderers smaller than this (largest world extent, metres) take light from probes instead of the lightmap.
    private const float ProbeLitBelow = 0.15f;
    // Lightmap UVs with more than this share of overlapping texels count as broken.
    private const float MaxOverlap = 0.03f;

    // Components that move, animate or reshape the object they sit on (and its children).
    private static readonly HashSet<string> SelfMovers = new()
    {
        "Rigidbody", "ArticulationBody", "CharacterController", "Animator", "Animation", "Cloth", "SkinnedMeshRenderer",
        "XRGrabInteractable", "XRSimpleInteractable", "XRBaseInteractable", "NetworkObject", "NetworkTransform",
        "GrabbableObject", "SnapObject", "PickableObjectProperties", "SurpriseAnimation", "PourAction", "DrawerSlide",
        "DoorController", "OpenDrawXAxis", "RotateBetweenAngles", "FloatFromTriggerBox", "MakeKinematic", "fixUpright",
        "EquipAction", "LiquidVolume", "CustomLiquidVolumeController", "LiquidPouring", "slideShrink", "PushButtonPress",
        "ValveHandwheel", "CapHandler", "SpinController", "GaugeNeedle", "HingeController",
        "HingeTurn", "PoseTween", "LiquidLevel", "ColorFader", "TempFillScript", "MoveObjectHere", "SnapFromHand",
        "VrObjectActive", "PlayAnimations", "TextMeshPro", "ParticleSystem", "TrailRenderer", "LineRenderer",
    };

    // Words in a script's name that mean it probably moves its own object.
    private static readonly string[] MoverWords =
    {
        "Grab", "Pour", "Hinge", "Spin", "Rotate", "Slide", "Drawer", "Door", "Float", "Liquid", "Tween", "Shake",
        "Wobble", "Needle", "Surprise", "Anim", "Pickable", "Equip", "Pipette", "Dropper", "Flask", "Fill", "Move",
    };

    // Scripts whose references are bookkeeping, not things they move.
    private static readonly string[] PassiveNamespaces =
    {
        "UnityEngine.UI", "TMPro", "Unity.Cinemachine", "UnityEngine.XR", "UnityEngine.InputSystem",
        "UnityEngine.EventSystems", "Unity.Netcode", "UnityEngine.Splines",
    };
    private static readonly HashSet<string> PassiveTypes = new()
    {
        "SceneSequenceManager", "SnapZoneNew", "UIAnchorPoint", "ChunkNode", "LoadBkgGarden", "LoadingScreen",
        "GameManager", "UIManager", "PlatformManager", "PlayerGuidanceManager", "ProbeVolume", "ProbeVolumePerSceneData",
        "PlanarObjectInteractor", "PlayerEvents", "EventReporter", "TriggerTracker",
    };

    private static readonly StringBuilder Report = new();

    // ================================================================== menu

    [MenuItem("Tools/Lighting/Prepare All Scenes For Baking")]
    public static void PrepareAll()
    {
        Report.Clear();
        Report.AppendLine($"Bake prep {DateTime.Now}, Unity {Application.unityVersion}");
        LightingSettings settings = EnsureSettings();
        var outside = new SortedSet<string>();
        foreach (string name in BakeScenes.Concat(ScreenScenes))
        {
            string path = $"Assets/Scenes/{name}.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) { Report.AppendLine($"\n== {name}: missing"); continue; }
            EditorUtility.DisplayProgressBar("Bake prep", name, 0f);
            try { InScene(path, scene => PrepareScene(scene, settings, outside, line => Report.AppendLine(line))); }
            catch (Exception e) { Report.AppendLine($"FAILED {name}: {e}"); Debug.LogException(e); }
        }
        EditorUtility.ClearProgressBar();
        Report.AppendLine("\n== Meshes that need hand-made lightmap UVs (lit by probes until then)");
        foreach (string s in outside) Report.AppendLine("  " + s);
        if (outside.Count == 0) Report.AppendLine("  none");
        WriteReport();
        AssetDatabase.SaveAssets();
        Debug.Log($"Bake prep done; report at {ReportPath}");
    }

    [MenuItem("Tools/Lighting/Prepare Open Scene For Baking")]
    public static void PrepareOpen()
    {
        Report.Clear();
        var outside = new SortedSet<string>();
        Scene scene = SceneManager.GetActiveScene();
        PrepareScene(scene, EnsureSettings(), outside, line => Report.AppendLine(line));
        Report.AppendLine("\nNeeds hand-made lightmap UVs:");
        foreach (string s in outside) Report.AppendLine("  " + s);
        EditorSceneManager.MarkSceneDirty(scene);
        WriteReport();
        Debug.Log($"Bake prep done for {scene.name} (not saved); report at {ReportPath}");
    }

    /// <summary>For scene builders: prepares the scene they just built, before they save it.</summary>
    public static void PrepareScene(Scene scene, Action<string> log) =>
        PrepareScene(scene, EnsureSettings(), new SortedSet<string>(), log);

    // ================================================================== one scene

    public static void PrepareScene(Scene scene, LightingSettings settings, ISet<string> outside, Action<string> log)
    {
        log($"\n== {scene.name}");
        Scene active = SceneManager.GetActiveScene();
        SceneManager.SetActiveScene(scene);
        try
        {
            GameObject[] roots = scene.GetRootGameObjects();
            HashSet<GameObject> dynamic = FindDynamic(scene, roots, log);
            var renderers = roots.SelectMany(r => r.GetComponentsInChildren<Renderer>(true)).ToList();
            bool screenOnly = ScreenScenes.Contains(scene.name) ||
                              !renderers.Any(r => r is MeshRenderer && r.gameObject.activeInHierarchy && !IsText(r));
            if (screenOnly)
            {
                log("  screen-only scene (UI, no lab geometry): nothing to bake, left as it is");
                return;
            }

            int nStatic = 0, nProbeLit = 0, nDynamic = 0, nUvFallback = 0;
            var importers = new Dictionary<string, ModelImporter>();
            foreach (Renderer r in renderers)
            {
                bool isDynamic = dynamic.Contains(r.gameObject) || !r.gameObject.activeInHierarchy ||
                                 r is not MeshRenderer || IsText(r) || MeshOf(r) == null;
                if (isDynamic) { MakeDynamic(r); nDynamic++; continue; }

                Mesh mesh = MeshOf(r);
                bool small = r.bounds.size.MaxComponent() < ProbeLitBelow;
                string why = "";
                bool uvOk = small || EnsureLightmapUVs(mesh, importers, out why);
                if (!uvOk)
                {
                    outside.Add($"{AssetDatabase.GetAssetPath(mesh)} :: {mesh.name} ({why}; e.g. {scene.name}/{PathOf(r.transform)})");
                    nUvFallback++;
                }
                MakeStatic(r, lightmapped: !small && uvOk);
                if (small || !uvOk) nProbeLit++; else nStatic++;
            }
            if (importers.Count > 0) log($"  turned on Generate Lightmap UVs for {importers.Count} model(s): " + string.Join(", ", importers.Keys.Select(Path.GetFileName)));

            SetLights(roots, dynamic, log);
            CeilingLights(scene, roots, renderers.Where(r => r is MeshRenderer && !dynamic.Contains(r.gameObject) &&
                                                             r.gameObject.activeInHierarchy && !IsText(r)).ToList(), log);
            roots = scene.GetRootGameObjects(); // the old ceiling light root is gone
            foreach (ReflectionProbe p in roots.SelectMany(r => r.GetComponentsInChildren<ReflectionProbe>(true)))
                if (p.mode != ReflectionProbeMode.Baked) { p.mode = ReflectionProbeMode.Baked; log($"  reflection probe {p.name} -> Baked"); }

            Lightmapping.lightingSettings = settings;
            BuildProbes(scene, roots, renderers, dynamic, log);
            log($"  {nStatic} lightmapped, {nProbeLit} static but probe-lit ({nUvFallback} for bad UVs), {nDynamic} dynamic");
            EditorSceneManager.MarkSceneDirty(scene);
        }
        finally
        {
            if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active);
        }
    }

    // ================================================================== classification

    private static HashSet<GameObject> FindDynamic(Scene scene, GameObject[] roots, Action<string> log)
    {
        var marked = new HashSet<GameObject>();
        var reasons = new Dictionary<GameObject, string>();
        void Mark(GameObject go, string why)
        {
            if (go == null || go.scene != scene) return;
            if (!reasons.ContainsKey(go)) reasons[go] = why;
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) marked.Add(t.gameObject);
        }

        // Surprise targets, found by name at run time.
        var config = AssetDatabase.LoadAssetAtPath<StudyConfig>("Assets/Resources/StudyConfig.asset");
        StudyLab lab = config != null ? config.Find(scene.name) : null;
        var surpriseNames = lab == null || string.IsNullOrEmpty(lab.surpriseTargetName)
            ? new HashSet<string>()
            : new HashSet<string>(lab.surpriseTargetName.Split(',').Select(s => s.Trim()));

        var all = roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();
        foreach (Transform t in all)
        {
            if (surpriseNames.Contains(t.name)) Mark(t.gameObject, "surprise target");
            if (PrefabUtility.IsPartOfPrefabInstance(t) && PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject) is { } src &&
                src.name == "PC_Player") Mark(t.gameObject, "player");
        }

        foreach (Component c in all.SelectMany(t => t.GetComponents<Component>()))
        {
            if (c == null || c is Transform) continue; // missing script
            string type = c.GetType().Name;
            if (SelfMovers.Contains(type) || c is Rigidbody || c is Animator || c is ParticleSystem ||
                (c is MonoBehaviour && MoverWords.Any(w => type.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)))
                Mark(c.gameObject, type);
            if (c is MonoBehaviour mb) ScanReferences(mb, scene, Mark);
        }

        log($"  dynamic roots: {reasons.Count}" + (reasons.Count == 0 ? "" : " (" + string.Join("; ",
            reasons.GroupBy(kv => kv.Value).OrderByDescending(g => g.Count())
                .Select(g => $"{g.Key}: {string.Join(", ", g.Take(6).Select(kv => kv.Key.name))}{(g.Count() > 6 ? $" +{g.Count() - 6}" : "")}")) + ")"));
        return marked;
    }

    // A script's scene references: what it moves (for movers and lab controllers) and what its events switch on/off.
    private static void ScanReferences(MonoBehaviour mb, Scene scene, Action<GameObject, string> mark)
    {
        Type type = mb.GetType();
        bool passive = PassiveTypes.Contains(type.Name) || typeof(SequenceStep).IsAssignableFrom(type) ||
                       PassiveNamespaces.Any(ns => (type.Namespace ?? "").StartsWith(ns));
        var so = new SerializedObject(mb);
        SerializedProperty p = so.GetIterator();
        while (p.Next(true))
        {
            if (p.propertyType != SerializedPropertyType.ObjectReference) continue;
            GameObject target = p.objectReferenceValue switch
            {
                GameObject g => g,
                Transform t => t.gameObject,
                Renderer r => r.gameObject,
                _ => null,
            };
            if (target == null || target.scene != scene) continue;

            if (p.propertyPath.EndsWith("m_Target"))
            {
                // UnityEvent call: switching objects on/off or moving them.
                string method = so.FindProperty(p.propertyPath.Replace("m_Target", "m_MethodName"))?.stringValue ?? "";
                if (method is "SetActive" or "set_enabled" or "SetParent" || method.StartsWith("set_local") || method.StartsWith("set_position") || method.StartsWith("set_rotation"))
                    mark(target, $"{method} from event");
                continue;
            }
            if (passive) continue;
            // A controller referencing its own ancestors (the station root) or a whole room doesn't move them.
            if (mb.transform.IsChildOf(target.transform)) continue;
            if (target.GetComponentsInChildren<Renderer>(true).Length > 40) continue;
            mark(target, $"moved by {type.Name}");
        }
    }

    private static bool IsText(Renderer r) =>
        r.GetComponents<Component>().Any(c => c != null && c.GetType().Name is "TextMeshPro" or "TextMesh");

    private static Mesh MeshOf(Renderer r) => r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;

    private static void MakeStatic(Renderer r, bool lightmapped)
    {
        var flags = StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic |
                    StaticEditorFlags.ReflectionProbeStatic;
        if (r.bounds.size.MaxComponent() > 1f) flags |= StaticEditorFlags.OccluderStatic;
        GameObjectUtility.SetStaticEditorFlags(r.gameObject, GameObjectUtility.GetStaticEditorFlags(r.gameObject) | flags);
        var mr = (MeshRenderer)r;
        mr.receiveGI = lightmapped ? ReceiveGI.Lightmaps : ReceiveGI.LightProbes;
        if (!lightmapped) mr.lightProbeUsage = LightProbeUsage.BlendProbes;
    }

    private static void MakeDynamic(Renderer r)
    {
        const StaticEditorFlags off = StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic |
                                      StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic |
                                      StaticEditorFlags.ReflectionProbeStatic;
        GameObjectUtility.SetStaticEditorFlags(r.gameObject, GameObjectUtility.GetStaticEditorFlags(r.gameObject) & ~off);
        if (IsText(r)) return;
        r.lightProbeUsage = LightProbeUsage.BlendProbes;
        r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
    }

    // ================================================================== lightmap UVs

    private static bool EnsureLightmapUVs(Mesh mesh, Dictionary<string, ModelImporter> changed, out string why)
    {
        why = "";
        string path = AssetDatabase.GetAssetPath(mesh);
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (!mesh.isReadable && importer == null) { why = "mesh not readable"; return false; }

        float overlap = UvOverlap(mesh, out bool outOfRange);
        if (overlap <= MaxOverlap && !outOfRange) return true;

        if (importer != null && !importer.generateSecondaryUV)
        {
            importer.generateSecondaryUV = true;
            importer.SaveAndReimport();
            changed[path] = importer;
            overlap = UvOverlap(mesh, out outOfRange);
            if (overlap <= MaxOverlap && !outOfRange) return true;
        }
        why = outOfRange ? "lightmap UVs outside 0-1" : $"lightmap UVs overlap {overlap:P0}";
        if (importer == null) why += ", no model importer (" + (string.IsNullOrEmpty(path) ? "built at run time" : Path.GetExtension(path)) + ")";
        else why += ", even with Generate Lightmap UVs";
        return false;
    }

    /// <summary>Share of covered texels that two or more triangles land on, in the UVs the lightmapper uses.</summary>
    private static float UvOverlap(Mesh mesh, out bool outOfRange)
    {
        outOfRange = false;
        var uvs = new List<Vector2>();
        mesh.GetUVs(1, uvs);
        if (uvs.Count == 0) mesh.GetUVs(0, uvs);
        if (uvs.Count == 0) { outOfRange = true; return 1f; }
        if (uvs.Any(u => u.x < -0.001f || u.y < -0.001f || u.x > 1.001f || u.y > 1.001f)) outOfRange = true;

        const int n = 256;
        var hits = new byte[n * n];
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
            int[] tris = mesh.GetTriangles(s);
            for (int i = 0; i + 2 < tris.Length; i += 3)
                Raster(uvs[tris[i]] * n, uvs[tris[i + 1]] * n, uvs[tris[i + 2]] * n, hits, n);
        }
        int covered = 0, overlapped = 0;
        foreach (byte h in hits) { if (h > 0) covered++; if (h > 1) overlapped++; }
        return covered == 0 ? 0f : (float)overlapped / covered;
    }

    private static void Raster(Vector2 a, Vector2 b, Vector2 c, byte[] hits, int n)
    {
        float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
        if (Mathf.Abs(area) < 1e-6f) return;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x))), x1 = Mathf.Min(n - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x, c.x)));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y, c.y))), y1 = Mathf.Min(n - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y, c.y)));
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f);
            float w0 = (b.x - p.x) * (c.y - p.y) - (c.x - p.x) * (b.y - p.y);
            float w1 = (c.x - p.x) * (a.y - p.y) - (a.x - p.x) * (c.y - p.y);
            float w2 = (a.x - p.x) * (b.y - p.y) - (b.x - p.x) * (a.y - p.y);
            bool inside = area > 0 ? w0 >= 0 && w1 >= 0 && w2 >= 0 : w0 <= 0 && w1 <= 0 && w2 <= 0;
            if (inside && hits[y * n + x] < 255) hits[y * n + x]++;
        }
    }

    // ================================================================== lights

    private static void SetLights(GameObject[] roots, HashSet<GameObject> dynamic, Action<string> log)
    {
        foreach (Light l in roots.SelectMany(r => r.GetComponentsInChildren<Light>(true)))
        {
            if (l.type == LightType.Rectangle || l.type == LightType.Disc) continue; // area lights only bake
            LightmapBakeType want = dynamic.Contains(l.gameObject) || !l.gameObject.activeInHierarchy || !l.enabled
                ? LightmapBakeType.Realtime : LightmapBakeType.Baked;
            if (l.lightmapBakeType != want)
            {
                log($"  light {l.name} ({l.type}): {l.lightmapBakeType} -> {want}");
                l.lightmapBakeType = want;
            }
            // A baked light without shadows lights every surface evenly and washes out every shadow under it.
            if (want == LightmapBakeType.Baked && l.shadows == LightShadows.None)
            {
                log($"  light {l.name}: shadows None -> Soft");
                l.shadows = LightShadows.Soft;
            }
            if (want == LightmapBakeType.Baked && l.type == LightType.Directional && l.shadowAngle < 1f) l.shadowAngle = 2f;
        }

        // Sun through the window: with no tone mapping (post-processing is off) a 2.5 sun plus a 1.0 fill burns
        // sunlit floor and benches to flat white. Cap the strongest baked directional and the others below it.
        var suns = roots.SelectMany(r => r.GetComponentsInChildren<Light>(true))
            .Where(l => l.type == LightType.Directional && l.lightmapBakeType == LightmapBakeType.Baked)
            .OrderByDescending(l => l.intensity).ToList();
        for (int i = 0; i < suns.Count; i++)
        {
            float cap = i == 0 ? MaxSun : MaxFill;
            if (suns[i].intensity <= cap) continue;
            log($"  light {suns[i].name}: intensity {suns[i].intensity:0.##} -> {cap}");
            suns[i].intensity = cap;
        }
    }

    private const float MaxSun = 1.2f, MaxFill = 0.4f;

    private const string CeilingRootName = "BakePrep_CeilingLights";
    // Target brightness of the floor under the fixtures from direct light (bounces add to it).
    private const float CeilingTarget = 1.5f;

    /// <summary>
    /// The room is closed (ceiling, walls), so the directional lights only reach the floor through the windows.
    /// Puts a baked rectangle light just under each ceiling fixture, so the room is lit from above and benches,
    /// cabinets and props cast soft shadows on the floor. Rebuilt each run.
    /// </summary>
    private static void CeilingLights(Scene scene, GameObject[] roots, List<Renderer> statics, Action<string> log)
    {
        foreach (GameObject r in roots.Where(r => r.name == CeilingRootName)) Object.DestroyImmediate(r);
        var slabs = statics.Where(r => r.bounds.size.x > 4f && r.bounds.size.z > 4f &&
                                         r.bounds.size.y < 0.15f * Mathf.Min(r.bounds.size.x, r.bounds.size.z)).ToList();
        float floorY, ceilY;
        Bounds ceilB;
        if (slabs.Count >= 2)
        {
            Renderer floorR = slabs.OrderBy(r => r.bounds.min.y).First(), ceilR = slabs.OrderByDescending(r => r.bounds.min.y).First();
            floorY = floorR.bounds.max.y; ceilY = ceilR.bounds.min.y; ceilB = ceilR.bounds;
        }
        else
        {
            // Room built as one mesh (walls, floor and ceiling together): use its box.
            Renderer room = statics.Where(r => r.bounds.size.x > 4f && r.bounds.size.z > 4f && r.bounds.size.y > 2f)
                .OrderByDescending(r => r.bounds.size.x * r.bounds.size.z).FirstOrDefault();
            if (room == null) { log("  ceiling lights: no floor/ceiling found, none added"); return; }
            floorY = room.bounds.min.y; ceilY = room.bounds.max.y; ceilB = room.bounds;
            log($"  ceiling lights: using the room mesh {room.name} for floor and ceiling");
        }
        if (ceilY - floorY < 2f) { log("  ceiling lights: ceiling not found above the floor, none added"); return; }

        // Fixtures: small flat things hanging from the ceiling, merged when they overlap (housing + diffuser).
        var boxes = new List<Bounds>();
        foreach (Renderer r in statics)
        {
            Bounds b = r.bounds;
            bool small = b.size.x is > 0.3f and < 5f && b.size.z is > 0.3f and < 5f && b.size.y < 0.8f;
            bool atCeiling = b.max.y > ceilY - 0.25f && b.min.y > ceilY - 1f && ceilB.Contains(new Vector3(b.center.x, ceilB.center.y, b.center.z));
            if (!small || !atCeiling) continue;
            int i = boxes.FindIndex(o => o.Intersects(b));
            if (i >= 0) { Bounds m = boxes[i]; m.Encapsulate(b); boxes[i] = m; } else boxes.Add(b);
        }
        if (boxes.Count == 0) { log("  ceiling lights: no fixtures found under the ceiling, none added"); return; }

        // Intensity so the floor under the middle of the room gets about CeilingTarget of direct light.
        var mid = new Vector3(boxes.Average(b => b.center.x), floorY, boxes.Average(b => b.center.z));
        float sum = boxes.Sum(b =>
        {
            Vector3 d = new Vector3(b.center.x, b.min.y, b.center.z) - mid;
            float cos = d.y / d.magnitude;
            return b.size.x * b.size.z * cos * cos / d.sqrMagnitude;
        });
        float intensity = CeilingTarget * Mathf.PI / Mathf.Max(sum, 1e-4f) / Mathf.PI;

        var root = new GameObject(CeilingRootName);
        SceneManager.MoveGameObjectToScene(root, scene);
        foreach (Bounds b in boxes)
        {
            var go = new GameObject("CeilingLight");
            go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(new Vector3(b.center.x, b.min.y - 0.02f, b.center.z), Quaternion.Euler(90f, 0f, 0f));
            var l = go.AddComponent<Light>();
            l.type = LightType.Rectangle;
            l.areaSize = new Vector2(b.size.x * 0.9f, b.size.z * 0.9f);
            l.lightmapBakeType = LightmapBakeType.Baked;
            l.color = new Color(1f, 0.97f, 0.92f);
            l.intensity = intensity;
            l.shadows = LightShadows.Soft;
        }
        log($"  ceiling lights: {boxes.Count} baked area lights at {ceilY - floorY:0.0} m, intensity {intensity:0.00}");
    }

    // ================================================================== bake

    [MenuItem("Tools/Lighting/Bake All Lab Scenes")]
    public static void BakeAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        foreach (string name in BakeScenes)
        {
            string path = $"Assets/Scenes/{name}.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) continue;
            Debug.Log($"Baking {name}");
            Lightmapping.BakeMultipleScenes(new[] { path });
        }
        Debug.Log("Bake all done");
    }

    [MenuItem("Tools/Lighting/Bake Blood Pressure (check)")]
    public static void BakeCheck()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Lightmapping.BakeMultipleScenes(new[] { "Assets/Scenes/BloodPressure.unity" });
        Debug.Log("Bake check done");
    }

    // ================================================================== light probes

    private static void BuildProbes(Scene scene, GameObject[] roots, List<Renderer> renderers, HashSet<GameObject> dynamic, Action<string> log)
    {
        foreach (GameObject r in roots.Where(r => r.name == ProbeRootName)) Object.DestroyImmediate(r);
        // Any other light probe group is left alone (none existed when this was written).

        var statics = renderers.Where(r => r is MeshRenderer && !dynamic.Contains(r.gameObject) && r.gameObject.activeInHierarchy && !IsText(r)).ToList();
        // Lab props that move: not the player rig, UI, or network objects.
        var movers = renderers.Where(r => dynamic.Contains(r.gameObject) && r.gameObject.activeInHierarchy && !IsText(r) &&
                                          r.bounds.size.MaxComponent() < 3f &&
                                          r.GetComponentInParent<CharacterController>(true) == null &&
                                          r.GetComponentInParent<Canvas>(true) == null &&
                                          !PathOf(r.transform).Contains("XR ") && !PathOf(r.transform).Contains("Network")).ToList();
        if (statics.Count == 0) return;
        // Keep the cluster around the bench: movers within 4 m (flat) of their median (doors and stray props get the coarse grid).
        if (movers.Count > 0)
        {
            float Median(IEnumerable<float> v) { var s = v.OrderBy(x => x).ToList(); return s[s.Count / 2]; }
            var mid = new Vector2(Median(movers.Select(r => r.bounds.center.x)), Median(movers.Select(r => r.bounds.center.z)));
            movers = movers.Where(r => (new Vector2(r.bounds.center.x, r.bounds.center.z) - mid).magnitude < 4f).ToList();
        }

        // Floor height: the lowest big horizontal surface; ceiling: the top of the room (capped).
        Bounds room = statics[0].bounds;
        foreach (Renderer r in statics) room.Encapsulate(r.bounds);
        float floor = statics.Where(r => r.bounds.size.x > 4f && r.bounds.size.z > 4f).Select(r => r.bounds.min.y).DefaultIfEmpty(room.min.y).Min();

        Bounds work;
        if (movers.Count > 0)
        {
            work = movers[0].bounds;
            foreach (Renderer r in movers) work.Encapsulate(r.bounds);
        }
        else work = new Bounds(room.center, Vector3.one * 4f);
        work.Expand(new Vector3(1.5f, 1f, 1.5f));
        float top = Mathf.Min(work.max.y, floor + 4.5f);

        Physics.SyncTransforms();
        var points = new List<Vector3>();
        void Grid(Bounds b, float step, float lo, float hi)
        {
            for (float x = b.min.x; x <= b.max.x + 1e-3f; x += step)
            for (float z = b.min.z; z <= b.max.z + 1e-3f; z += step)
            for (float y = lo; y <= hi + 1e-3f; y += step)
            {
                var p = new Vector3(x, y, z);
                if (Physics.CheckSphere(p, 0.05f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (statics.Any(r => r.bounds.size.MaxComponent() < 6f && r.bounds.Contains(p))) continue; // inside furniture
                if (points.Any(q => (q - p).sqrMagnitude < step * step * 0.2f)) continue;
                points.Add(p);
            }
        }
        // Work area every 0.75 m (more if the area is large) (the bench and everything the player moves); the room every 2.5 m around it.
        float step = 0.75f;
        while (work.size.x / step * (work.size.z / step) * ((top - floor) / step) > 1200f) step += 0.25f;
        Grid(work, step, Mathf.Max(floor + 0.2f, work.min.y), top);
        var around = new Bounds(work.center, new Vector3(work.size.x + 10f, 0f, work.size.z + 10f));
        var roomFlat = new Bounds(new Vector3(room.center.x, 0, room.center.z), new Vector3(room.size.x - 0.5f, 0f, room.size.z - 0.5f));
        var coarse = new Bounds();
        coarse.SetMinMax(new Vector3(Mathf.Max(around.min.x, roomFlat.min.x), 0, Mathf.Max(around.min.z, roomFlat.min.z)),
                         new Vector3(Mathf.Min(around.max.x, roomFlat.max.x), 0, Mathf.Min(around.max.z, roomFlat.max.z)));
        Grid(coarse, 2.5f, floor + 0.3f, floor + 3.3f);

        var go = new GameObject(ProbeRootName);
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<LightProbeGroup>().probePositions = points.ToArray();
        GameObjectUtility.SetStaticEditorFlags(go, 0);
        log($"  light probes: {points.Count} (work area {work.size.x:0.0} x {work.size.z:0.0} m, floor at {floor:0.00})");
    }

    // ================================================================== lighting settings

    public static LightingSettings EnsureSettings()
    {
        var s = AssetDatabase.LoadAssetAtPath<LightingSettings>(SettingsPath);
        if (s != null) return s;
        LabSceneKit.EnsureFolder(Path.GetDirectoryName(SettingsPath).Replace('\\', '/'));
        s = new LightingSettings
        {
            name = "LabBake",
            bakedGI = true,
            realtimeGI = false,
            mixedBakeMode = MixedLightingMode.Shadowmask,
            lightmapper = LightingSettings.Lightmapper.ProgressiveGPU,
            lightmapResolution = 12f,  // texels per metre; the room is ~1.8x real size
            lightmapPadding = 4,
            lightmapMaxSize = 1024,
            lightmapCompression = LightmapCompression.NormalQuality,
            directionalityMode = LightmapsMode.NonDirectional, // cheaper on Quest
            ao = true,
            aoMaxDistance = 0.6f,
            aoExponentIndirect = 1f,
            aoExponentDirect = 0f,
            directSampleCount = 32,
            indirectSampleCount = 256,
            environmentSampleCount = 128,
            maxBounces = 2,
            filteringMode = LightingSettings.FilterMode.Auto,
        };
        AssetDatabase.CreateAsset(s, SettingsPath);
        return s;
    }

    // ================================================================== helpers

    private static void InScene(string path, Action<Scene> work)
    {
        Scene scene = SceneManager.GetSceneByPath(path);
        bool wasOpen = scene.IsValid() && scene.isLoaded;
        if (!wasOpen) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            work(scene);
            EditorSceneManager.SaveScene(scene);
        }
        finally
        {
            if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

    private static float MaxComponent(this Vector3 v) => Mathf.Max(v.x, Mathf.Max(v.y, v.z));

    private static void WriteReport()
    {
        Directory.CreateDirectory("Logs");
        File.WriteAllText(ReportPath, Report.ToString());
    }
}
