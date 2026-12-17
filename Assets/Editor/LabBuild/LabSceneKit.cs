using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

/// <summary>
/// Shared helpers for the study labs' scene builders (started from the Hooke's law builder, since removed).
///
///     [MenuItem("Tools/Labs/Build Titration")]
///     static void Build() => LabSceneKit.Build(new LabSceneKit.Spec { sceneName = "Titration", ... }, kit =>
///     {
///         kit.PlaceBench(1.6f, 0.75f);
///         GameObject flask = kit.Part("ConicalFlask", "ConicalFlask", "Conical flask", kit.Bench(0.2f, -0.1f), out var grab);
///         var s01 = kit.WalkStep("01_WalkToBench", "Go to the Lab Bench", "Walk up to the lab bench.");
///         var s02 = kit.Step&lt;CompleteOnFunctionStep&gt;("02_...", "Title", "Instruction", flask);
///         kit.Click(flask, s02, s02.CompleteStep);
///         kit.FinishSteps(s01, s02);
///     });
///
/// Build() copies the source scene (MttAssay by default), strips its props and steps but keeps the player, managers,
/// UI, garden loader, POI prefab, lights and the standard lab room furniture, runs your callback, saves the scene,
/// adds it to Build Settings and writes the StudyConfig entry. Every step is set to completeType Instant.
/// Progress goes to &lt;root&gt;/BuildLog.txt. Lighting is never baked.
///
/// Coordinates: kit.P(x, y, z) is in the bench frame (x to the player's right, y up, z away from the player,
/// origin on the floor under the bench centre). kit.Bench(x, z) is a point on the bench top.
/// Labkit models (Blender, Z up, front -Y) are spawned turned so their front faces the player (kit.KitRotation);
/// kit.BPoint(model, blenderXYZ) turns a point given in a model's Blender coordinates into world space.
/// </summary>
public class LabSceneKit
{
    public class Spec
    {
        public string sceneName;                 // e.g. "Titration" -> Assets/Scenes/Titration.unity
        public string displayName;               // StudyConfig display name
        public string root;                      // lab folder, e.g. "Assets/Titration" (BuildLog.txt, Materials/)
        public string[] modelDirs;               // folders Spawn() searches, e.g. { "Assets/Models/Titration/" }
        public string triggerStepName;           // StudyConfig trigger
        public string surpriseTargetName;        // StudyConfig surprise target (comma-separated extras allowed)
        public SurpriseAnimation.Motion surpriseMotion = SurpriseAnimation.Motion.Hop;
        public string sourceScene = "Assets/Scenes/MttAssay.unity";
        public bool askBeforeRebuild = true;
    }

    private const string StudyConfigPath = "Assets/Resources/StudyConfig.asset";

    // Infrastructure kept from the source scene copy (everything else at the root is removed).
    private static readonly HashSet<string> KeepRoots = new()
    {
        "XR Interaction Setup (MP Variant)", "XRI Network Game Manager", "NetworkManager_VR_Mutliplayer_Template",
        "===== Managers =====", "Managers", "===== Lighting ========", "Directional Light",
        "===== Garden Lighting =====", "=== Sequence Objects ====", "====== Steps =======",
        "EventSystem", "Cinemachine", "LoadingScreen", "Floating Display", "GrabbedShadow", "Confetti_PS",
        "POI", "PC_Player", "LabRoom", "LabRoom 1",
    };

    // FBX export axes: Blender X, Y, Z in an imported model's local space (measured on the PumpRig build).
    private static readonly Vector3 Bx = new(-1f, 0f, 0f), By = new(0f, 0f, -1f), Bz = new(0f, 1f, 0f);

    public readonly Spec spec;
    public readonly Scene scene;
    public string ScenePath => $"Assets/Scenes/{spec.sceneName}.unity";

    public Transform Rig { get; private set; }       // bench frame
    public Vector3 Right { get; private set; }
    public Vector3 Up { get; private set; } = Vector3.up;
    public Vector3 Fwd { get; private set; }
    public float FloorY { get; private set; }
    public float BenchHeight { get; private set; } = 0.9f;
    public Quaternion KitRotation { get; private set; }  // labkit model front toward the player, Blender Z up
    public Transform Player { get; private set; }
    public Collider PlayerCollider { get; private set; }
    public Transform Room { get; private set; }
    public Transform StepsRoot { get; private set; }
    public PlanarObjectInteractor Poi { get; private set; }
    public Transform PoiPlane { get; private set; }
    public Transform PoiBackPlane { get; private set; }
    public Material SnapMaterial { get; private set; }
    public GameObject SnapParticles { get; private set; }
    public AudioClip SnapAudio { get; private set; }

    /// <summary>Where every step's instruction panel goes unless the step says otherwise (world space).</summary>
    public Vector3 PanelAt;
    public float PanelScale = 0.6f;

    private GameObject _anchorTemplate;
    private static readonly System.Text.StringBuilder LogLines = new();

    private LabSceneKit(Spec spec, Scene scene)
    {
        this.spec = spec;
        this.scene = scene;
    }

    // ================================================================== entry point

    public static void Build(Spec spec, System.Action<LabSceneKit> build)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string scenePath = $"Assets/Scenes/{spec.sceneName}.unity";
        if (spec.askBeforeRebuild && AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) != null &&
            !EditorUtility.DisplayDialog($"Rebuild {spec.displayName}?",
                $"{scenePath} already exists. Rebuild it from {System.IO.Path.GetFileNameWithoutExtension(spec.sourceScene)}? " +
                "Hand edits to that scene will be lost.", "Rebuild", "Cancel"))
            return;

        EnsureFolder("Assets/Scenes");
        EnsureFolder(spec.root + "/Materials");
        AssetDatabase.DeleteAsset(scenePath);
        if (!AssetDatabase.CopyAsset(spec.sourceScene, scenePath))
        {
            Debug.LogError($"{spec.displayName}: could not copy {spec.sourceScene}.");
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        Lightmapping.lightingDataAsset = null; // the source's baked shadows belong to furniture that is gone

        var kit = new LabSceneKit(spec, scene);
        LogLines.Clear();
        kit.Log($"Build started {System.DateTime.Now}, Unity {Application.unityVersion}");
        try
        {
            kit.Log("cleaning scene"); kit.CleanScene();
            build(kit);
            LabScaler.Apply(kit.Rig, kit.StepsRoot, kit.Room, kit.Player, kit.Poi, kit.BenchHeight, kit.Log);
            if (kit._anchorTemplate != null) Object.DestroyImmediate(kit._anchorTemplate);
            kit.Log("done");
        }
        catch (System.Exception e)
        {
            kit.Log("FAILED: " + e);
            Debug.LogException(e);
            EditorUtility.DisplayDialog($"{spec.displayName} build failed",
                e.Message + $"\n\nDetails are in {spec.root}/BuildLog.txt.", "OK");
            return;
        }
        finally
        {
            System.IO.File.WriteAllText(spec.root + "/BuildLog.txt", LogLines.ToString());
        }

        BakePrep.PrepareScene(scene, line => System.IO.File.AppendAllText(spec.root + "/BuildLog.txt", line + "\n"));
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        RegisterScene(scenePath);
        kit.AddStudyConfigEntry();
        AssetDatabase.SaveAssets();
        Debug.Log($"{spec.displayName}: scene built at {scenePath}. Lighting was not baked. Log: {spec.root}/BuildLog.txt");
    }

    public void Log(string line) => LogLines.AppendLine(line);

    // ================================================================== project registration

    private static void RegisterScene(string scenePath)
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes
            .Select(s =>
            {
                string path = s.guid.Empty() ? s.path : AssetDatabase.GUIDToAssetPath(s.guid);
                return string.IsNullOrEmpty(path) || path == s.path ? s : new EditorBuildSettingsScene(path, s.enabled);
            })
            .ToList();
        if (!scenes.Any(s => s.path == scenePath))
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private void AddStudyConfigEntry()
    {
        var config = AssetDatabase.LoadAssetAtPath<StudyConfig>(StudyConfigPath);
        if (config == null)
        {
            Debug.LogWarning($"{spec.displayName}: no StudyConfig at {StudyConfigPath}; add the lab by hand.");
            return;
        }
        StudyLab lab = config.Find(spec.sceneName);
        if (lab == null)
        {
            lab = new StudyLab();
            config.labs.Add(lab);
        }
        lab.sceneName = spec.sceneName;
        lab.displayName = spec.displayName;
        lab.triggerStepName = spec.triggerStepName;
        lab.surpriseTargetName = spec.surpriseTargetName;
        lab.surpriseMotion = spec.surpriseMotion;
        EditorUtility.SetDirty(config);
    }

    public static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    // ================================================================== scene cleanup

    private void CleanScene()
    {
        // The source's snap zones give the look and sound the player knows; keep them for the new zones.
        SnapZoneNew template = Object.FindObjectsByType<SnapZoneNew>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(z => z.gameObject.scene == scene);
        if (template != null)
        {
            var so = new SerializedObject(template);
            SnapMaterial = so.FindProperty("SnapMaterial").objectReferenceValue as Material;
            SnapParticles = so.FindProperty("onSnapParticlePrefab").objectReferenceValue as GameObject;
            SnapAudio = so.FindProperty("onSnapAudioClip").objectReferenceValue as AudioClip;
        }
        Log($"snap zone look from {(template != null ? template.name : "nothing")}");

        var removed = new List<string>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (KeepRoots.Contains(root.name) || StandardLabRoom.IsFurniture(root.name)) continue;
            removed.Add(root.name);
            Object.DestroyImmediate(root);
        }
        Log("removed: " + string.Join(", ", removed));
        Room = StandardLabRoom.Keep(scene, Log);

        StepsRoot = scene.GetRootGameObjects().First(r => r.name == "====== Steps =======").transform;
        UIAnchorPoint anchor = StepsRoot.GetComponentsInChildren<UIAnchorPoint>(true).FirstOrDefault();
        if (anchor != null)
        {
            _anchorTemplate = Object.Instantiate(anchor.gameObject);
            _anchorTemplate.name = "UIAnchorPoint";
            _anchorTemplate.SetActive(false);
        }
        for (int i = StepsRoot.childCount - 1; i >= 0; i--)
            Object.DestroyImmediate(StepsRoot.GetChild(i).gameObject);

        var player = Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
        if (player != null)
        {
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(player.gameObject);
            Player = root != null ? root.transform : player.transform.root;
            PlayerCollider = Player.GetComponentInChildren<CharacterController>(true);
            if (PlayerCollider == null)
                PlayerCollider = Player.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => !c.isTrigger);
        }
        if (Player == null) Debug.LogWarning($"{spec.displayName}: no PC_Player found.");

        Poi = Object.FindObjectsByType<PlanarObjectInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(p => p.gameObject.scene == scene);
        if (Poi != null)
        {
            var poiSo = new SerializedObject(Poi);
            PoiPlane = (poiSo.FindProperty("plane").objectReferenceValue as GameObject)?.transform;
            PoiBackPlane = (poiSo.FindProperty("back_plane").objectReferenceValue as GameObject)?.transform;
        }
        Log($"POI: {(Poi != null ? Poi.name : "none")}");
    }

    // ================================================================== bench

    /// <summary>
    /// Puts the bench frame in the middle of the room the player starts in, facing away from the player along a room
    /// axis, adds a bench block (size in metres, 0 depth skips it), moves the player standDistance back from it and
    /// clears the room's furniture around it. Call it first.
    /// </summary>
    public void PlaceBench(float width = 1.4f, float depth = 0.7f, float height = 0.9f, float standDistance = 5.0f,
        float clearMargin = 1.5f, Material benchMaterial = null)
    {
        BenchHeight = height;
        Vector3 playerPos = Player != null ? Player.position : Vector3.zero;
        Bounds floor = new Bounds(playerPos, new Vector3(8f, 0f, 8f));
        float best = float.MaxValue;
        foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r.gameObject.scene != scene || r.name != "Floor") continue;
            Vector3 c = r.bounds.ClosestPoint(new Vector3(playerPos.x, r.bounds.center.y, playerPos.z));
            float d = Vector2.Distance(new Vector2(c.x, c.z), new Vector2(playerPos.x, playerPos.z));
            if (d < best) { best = d; floor = r.bounds; }
        }
        FloorY = floor.max.y;
        Log($"floor {floor.size.x:0.0} x {floor.size.z:0.0} m at y={FloorY:0.00}, center {floor.center}, player {playerPos}");

        Vector3 center = new Vector3(floor.center.x, FloorY, floor.center.z);
        Vector3 toCenter = center - new Vector3(playerPos.x, FloorY, playerPos.z);
        Vector3 fwd = toCenter.sqrMagnitude > 0.25f ? toCenter.normalized : Vector3.forward;
        Fwd = Mathf.Abs(fwd.x) > Mathf.Abs(fwd.z) ? new Vector3(Mathf.Sign(fwd.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(fwd.z));
        Right = Vector3.Cross(Up, Fwd);

        Rig = new GameObject(spec.sceneName + "Lab").transform;
        SceneManager.MoveGameObjectToScene(Rig.gameObject, scene);
        Rig.SetPositionAndRotation(center, Quaternion.LookRotation(Fwd, Up));
        // Blender -Y (a labkit model's front) toward the player, Blender Z up.
        KitRotation = Quaternion.LookRotation(Up, -Fwd) * Quaternion.Inverse(Quaternion.LookRotation(B(Vector3.forward), B(Vector3.down)));

        if (Player != null)
        {
            // standDistance is from the bench centre in the (1.8x) room, so after LabScaler the player starts ~2 m behind the
            // walk-up trigger (WalkStep) and has to walk to the bench. Kept 1.5 m off the wall behind.
            float halfDepth = Mathf.Abs(Vector3.Dot(floor.extents, new Vector3(Mathf.Abs(Fwd.x), 0, Mathf.Abs(Fwd.z))));
            Vector3 spawn = center - Fwd * Mathf.Min(standDistance, halfDepth - 1.5f);
            Player.position = new Vector3(spawn.x, playerPos.y, spawn.z);
            Player.rotation = Quaternion.LookRotation(Fwd, Up);
        }

        if (depth > 0f)
        {
            if (SpawnTable(Rig, P(0f, 0f, 0f), KitRotation, width, depth, height) == null)
            {
                Material mat = benchMaterial != null ? benchMaterial : MakeMaterial("M_" + spec.sceneName + "_Bench", new Color(0.36f, 0.37f, 0.4f), 0.2f, 0.3f);
                Block("Bench", Rig, P(0f, height / 2f, 0f), new Vector3(width, height, depth), mat);
            }
        }
        PanelAt = P(-width * 0.3f, height + 0.75f, 0.15f);
        if (Room != null) StandardLabRoom.ClearAround(Room, Rig, Player, clearMargin, Log);
    }

    private const string TableDir = "Assets/Models/LabTable";

    /// <summary>
    /// The lab table model for a width x depth m bench, 0.9 m high, named "Bench", with a box
    /// collider around it. position is the floor point under the middle of the top; kitRotation turns a labkit model's front
    /// (drawer side) toward the player. Returns null when there is no table that size (or height), so the caller keeps its block.
    /// </summary>
    public static GameObject SpawnTable(Transform parent, Vector3 position, Quaternion kitRotation, float width, float depth, float height = 0.9f)
    {
        string path = $"{TableDir}/LabTable_{Mathf.RoundToInt(width * 100)}x{Mathf.RoundToInt(depth * 100)}.fbx";
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null || Mathf.Abs(height - 0.9f) > 0.005f) return null;

        // One shared material for every table: M_LabTable -> LabTable.mat on the LabTable atlas.
        string matPath = TableDir + "/LabTable.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LabTable_BaseColor.png");
            mat.SetTexture("_BaseMap", baseMap);
            mat.mainTexture = baseMap;
            mat.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/LabTable_AO.png"));
            AssetDatabase.CreateAsset(mat, matPath);
            ApplyMetallicSmoothness(mat, "LabTable");
            AssetDatabase.SaveAssets();
        }
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_LabTable");
        if (!importer.GetExternalObjectMap().TryGetValue(id, out Object cur) || cur != mat)
        {
            importer.AddRemap(id, mat);
            importer.SaveAndReimport();
            asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        go.name = "Bench";
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(position, kitRotation);
        FitBox(go, go.AddComponent<BoxCollider>(), 1f);
        return go;
    }

    /// <summary>A point in the bench frame (x right, y up from the floor, z away from the player).</summary>
    public Vector3 P(float x, float y, float z) => Rig.TransformPoint(new Vector3(x, y, z));

    /// <summary>A point on the bench top.</summary>
    public Vector3 Bench(float x, float z, float above = 0f) => P(x, BenchHeight + above, z);

    // ================================================================== models

    public static Vector3 B(Vector3 blender) => blender.x * Bx + blender.y * By + blender.z * Bz;

    /// <summary>World position of a point given in a model's Blender coordinates (metres).</summary>
    public static Vector3 BPoint(GameObject model, Vector3 blender) => model.transform.TransformPoint(B(blender));

    /// <summary>A Blender-space direction of a model, in the local space of one of its parts.</summary>
    public static Vector3 BLocalDir(GameObject model, Transform part, Vector3 blender) =>
        part.InverseTransformDirection(model.transform.TransformDirection(B(blender))).normalized;

    /// <summary>World direction of a Blender-space direction of a model.</summary>
    public static Vector3 BDir(GameObject model, Vector3 blender) => model.transform.TransformDirection(B(blender)).normalized;

    /// <summary>Turns a labkit model's Blender direction into a world direction (the rest are kept as near as possible).</summary>
    public static Quaternion AlignRotation(Vector3 blenderA, Vector3 worldA, Vector3 blenderB, Vector3 worldB) =>
        Quaternion.LookRotation(worldA, worldB) * Quaternion.Inverse(Quaternion.LookRotation(B(blenderA), B(blenderB)));

    public GameObject Spawn(string model, Transform parent = null, string name = null)
    {
        string path = model.EndsWith(".fbx") ? model : (spec.modelDirs ?? new string[0])
            .Select(d => d.TrimEnd('/') + "/" + model + ".fbx").FirstOrDefault(p => AssetDatabase.LoadAssetAtPath<GameObject>(p) != null);
        var asset = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
        if (asset == null) throw new System.Exception($"{spec.displayName}: missing model {model} (looked in {string.Join(", ", spec.modelDirs ?? new string[0])})");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        go.transform.SetParent(parent != null ? parent : Rig, false);
        go.transform.rotation = KitRotation;
        if (name != null) go.name = name;
        return go;
    }

    public static Transform Child(GameObject go, string name)
    {
        Transform[] all = go.GetComponentsInChildren<Transform>(true);
        // Blender renames an object whose name another prop in the same file already uses ("Socket_Tip.001").
        Transform found = all.FirstOrDefault(t => t.name == name) ??
                          all.FirstOrDefault(t => t.name.StartsWith(name + ".") && int.TryParse(t.name.Substring(name.Length + 1), out _));
        if (found == null)
            throw new System.Exception($"{go.name} has no child '{name}'. Children: " +
                                       string.Join(", ", go.GetComponentsInChildren<Transform>(true).Select(t => t.name)));
        return found;
    }

    public static Vector3 Socket(GameObject go, string socket) => Child(go, socket).position;

    /// <summary>Moves a model so its lowest renderer point sits on height y (world), keeping x/z.</summary>
    public static void RestOn(GameObject go, float y)
    {
        float bottom = go.GetComponentsInChildren<Renderer>().Select(r => r.bounds.min.y).Min();
        go.transform.position += Vector3.up * (y - bottom + 0.0005f);
    }

    /// <summary>
    /// A model that stays put (machine, sign, rack): placed with its origin at position, plus a box collider so it can be
    /// clicked. label (optional) is the name shown at the bottom of the screen when the player looks at it.
    /// </summary>
    public GameObject Prop(string model, string name, Vector3 position, Quaternion? rotation = null, bool collider = true,
        string label = null)
    {
        GameObject go = Spawn(model, Rig, name);
        go.transform.SetPositionAndRotation(position, rotation ?? KitRotation);
        if (collider) FitBox(go, go.AddComponent<BoxCollider>(), 1f);
        if (label != null) Label(go, label);
        return go;
    }

    /// <summary>A model the player picks up: Rigidbody, a box collider around it, and a GrabbableObject. Rests on benchPoint.</summary>
    public GameObject Part(string model, string name, string label, Vector3 benchPoint, out GrabbableObject grab,
        Quaternion? rotation = null, bool restOnBench = true)
    {
        GameObject go = Spawn(model, Rig, name);
        go.transform.SetPositionAndRotation(benchPoint, KitRotation);
        var box = go.AddComponent<BoxCollider>();
        FitBox(go, box, 1f); // fitted in the assembled pose, so it's the same whichever way the part starts
        go.transform.rotation = rotation ?? KitRotation;
        if (restOnBench) RestOn(go, benchPoint.y);

        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.2f;
        grab = go.AddComponent<GrabbableObject>();
        grab.objectName = label;
        grab.canGrab = true;
        grab.canEquip = true;
        grab.canSnap = true;
        grab.inSnapPosition = false;
        grab.rb = rb;
        EditorUtility.SetDirty(grab);
        return go;
    }

    /// <summary>A pose marker (for PourAction poses, POI views...): an empty under the rig.</summary>
    public Transform Pose(string name, Vector3 position, Quaternion rotation, Transform parent = null)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent != null ? parent : Rig, false);
        t.SetPositionAndRotation(position, rotation);
        return t;
    }

    // ================================================================== hover names

    /// <summary>
    /// The name shown at the bottom of the screen while the player looks at go (HoverName). Grabbable parts already show
    /// their objectName; this is for props, or to override a part's name. The player has to look at one of go's colliders.
    /// </summary>
    public static void Label(GameObject go, string text)
    {
        var named = go.GetComponent<HoverName>() ?? go.AddComponent<HoverName>();
        named.label = text;
        EditorUtility.SetDirty(named);
    }

    // ================================================================== snap zones

    /// <summary>A snap zone whose snap point puts the part's origin at snapPosition; the trigger is the part's box there.</summary>
    public SnapZoneNew Zone(string name, GameObject part, GrabbableObject grab, Vector3 snapPosition, Quaternion? rotation = null,
        Transform parent = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent != null ? parent : Rig, false);
        go.transform.SetPositionAndRotation(snapPosition, rotation ?? KitRotation);
        var point = new GameObject("SnapPoint").transform;
        point.SetParent(go.transform, false);

        var partBox = part.GetComponent<BoxCollider>();
        var trigger = go.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = partBox != null ? partBox.center : Vector3.zero;
        trigger.size = Vector3.Max((partBox != null ? partBox.size : Vector3.one * 0.05f) * 1.3f, Vector3.one * 0.06f);

        var zone = go.AddComponent<SnapZoneNew>();
        zone.snappableGrabbables = new List<GrabbableObject> { grab };
        zone.snapPoint = point;
        zone.SnapMaterial = SnapMaterial;
        zone.SnapZoneActive = false; // its step turns it on
        Set(zone, "onSnapParticlePrefab", SnapParticles);
        Set(zone, "onSnapAudioClip", SnapAudio);
        // Without the particle prefab the zone never sets up its audio either, so both go off together.
        Set(zone, "spawnParticlesOnSnap", SnapParticles != null);
        Set(zone, "playAudioEffectOnSnap", SnapParticles != null && SnapAudio != null);
        EditorUtility.SetDirty(zone);
        return zone;
    }

    public static UnityEvent OnSnap(SnapZoneNew zone) =>
        (UnityEvent)typeof(SnapZoneNew).GetField("OnSnap", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(zone);

    // ================================================================== steps

    /// <summary>A step under the Steps root with its UIAnchorPoint (at PanelAt unless panelAt is given) and an arrow at target.</summary>
    public T Step<T>(string name, string title, string instruction, GameObject target, Vector3? panelAt = null) where T : SequenceStep
    {
        var go = new GameObject(name);
        go.transform.SetParent(StepsRoot, false);
        go.transform.SetPositionAndRotation(target != null ? target.transform.position : Rig.position, Rig.rotation);

        GameObject anchor;
        if (_anchorTemplate != null)
        {
            anchor = Object.Instantiate(_anchorTemplate, go.transform);
            anchor.name = "UIAnchorPoint";
            anchor.SetActive(true);
        }
        else
        {
            anchor = new GameObject("UIAnchorPoint");
            anchor.transform.SetParent(go.transform, false);
        }
        anchor.transform.SetSiblingIndex(0);
        anchor.transform.SetPositionAndRotation(panelAt ?? PanelAt, Rig.rotation);

        var step = go.AddComponent<T>();
        step.platformType = SequenceStep.PlatformType.Both;
        step.panelType = TextPanel.PanelType.Instruction;
        step.UIAnchorPos = anchor.transform;
        step.PanelScale = PanelScale;
        step.SequenceStepName = title;
        step.SequenceInstruction = instruction;
        step.SequenceCompleteText = "[COMPLETE_TEXT]";
        step.timeToWait = 0f;

        if (target != null)
        {
            var so = new SerializedObject(step);
            so.FindProperty("arrowPointerData.displayPointer").boolValue = true;
            so.FindProperty("arrowPointerData.pointAtObject").objectReferenceValue = target;
            so.FindProperty("arrowPointerData.offset").vector3Value = new Vector3(0f, 0.15f, 0f);
            so.FindProperty("arrowPointerData.bobScale").floatValue = 0.15f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        return step;
    }

    /// <summary>Walk-in step: a trigger box across the front of the bench that completes when the player enters it.</summary>
    public TriggerEnterStep WalkStep(string name, string title, string instruction, GameObject pointAt = null)
    {
        var step = Step<TriggerEnterStep>(name, title, instruction, pointAt);
        step.transform.SetPositionAndRotation(P(0f, 1.0f, -0.95f), Rig.rotation);
        var zone = step.gameObject.AddComponent<BoxCollider>();
        zone.isTrigger = true;
        zone.size = new Vector3(2.0f, 2.0f, 0.9f);
        if (PlayerCollider != null) SetList(step, "collidersToPutInTrigger", new Object[] { PlayerCollider });
        else Debug.LogWarning($"{spec.displayName}: no player collider; set {name}'s collider list by hand.");
        return step;
    }

    /// <summary>Grab-and-snap step: the part goes into its zone and can't be picked up again.</summary>
    public SnapObjectToZoneStep SnapStep(string name, string title, string instruction, GameObject part, GrabbableObject grab,
        SnapZoneNew zone)
    {
        var step = Step<SnapObjectToZoneStep>(name, title, instruction, part);
        Set(step, "objectToSnap", part);
        Set(step, "zoneToSnapTo", zone);
        Set(step, "keepZoneActiveAfterStep", false);
        Set(step, "disableCanGrabOnSnap", true);
        Set(step, "disableCanEquipOnSnap", true);
        step.SequenceGrabbableObjects = new List<GrabbableObject> { grab };
        EditorUtility.SetDirty(step);
        return step;
    }

    /// <summary>Click step: clicking `clickable` while this step runs completes it (plus any extra calls).</summary>
    public CompleteOnFunctionStep ClickStep(string name, string title, string instruction, GameObject clickable,
        params UnityAction[] alsoCall)
    {
        var step = Step<CompleteOnFunctionStep>(name, title, instruction, clickable);
        UnityEvent click = Click(clickable, step);
        foreach (UnityAction call in alsoCall) UnityEventTools.AddPersistentListener(click, call);
        UnityEventTools.AddPersistentListener(click, step.CompleteStep);
        return step;
    }

    /// <summary>
    /// The UnityEvent run when `clickable` is clicked during `step` (StepClickTarget; it needs a collider). Add calls
    /// with UnityEventTools, or with the Call / SetActive / SetEnabled helpers below.
    /// </summary>
    public static UnityEvent Click(GameObject clickable, SequenceStep step)
    {
        var target = clickable.GetComponent<StepClickTarget>();
        if (target == null) target = clickable.AddComponent<StepClickTarget>();
        if (clickable.GetComponent<Collider>() == null) FitBox(clickable, clickable.AddComponent<BoxCollider>(), 1f);
        var binding = new StepClickTarget.Binding { step = step };
        target.bindings.Add(binding);
        EditorUtility.SetDirty(target);
        return binding.onClick;
    }

    public static void Call(UnityEvent e, UnityAction call) => UnityEventTools.AddPersistentListener(e, call);
    public static void SetActive(UnityEvent e, GameObject go, bool active) => UnityEventTools.AddBoolPersistentListener(e, go.SetActive, active);

    /// <summary>Turns a collider or behaviour on or off from an event (e.g. keep a part unclickable until something finishes).</summary>
    public static void SetEnabled(UnityEvent e, Component c, bool on)
    {
        MethodInfo setter = c.GetType().GetProperty("enabled")?.GetSetMethod();
        if (setter == null) throw new System.Exception($"{c.GetType().Name} has no 'enabled'");
        var action = (UnityAction<bool>)System.Delegate.CreateDelegate(typeof(UnityAction<bool>), c, setter);
        UnityEventTools.AddBoolPersistentListener(e, action, on);
    }

    /// <summary>
    /// A POI close-up step: the view moves to viewFrom (looking at viewAt); the player drags the part across the view
    /// plane, turns it with Q/E and drops it on its zone. PoiAlignedSnap opens the zone only while the part is turned
    /// the right way and ends the close-up on the snap. Call ConfigurePoi once with every close-up part.
    /// </summary>
    public PlanarInteractionStep PoiStep(string name, string title, string instruction, GameObject part, GrabbableObject grab,
        SnapZoneNew zone, Vector3 viewFrom, Vector3 viewAt, Vector3 panelAt, Vector3? partLocalUp = null)
    {
        if (Poi == null) throw new System.Exception($"{spec.displayName}: no POI (PlanarObjectInteractor) in the scene.");
        var step = Step<PlanarInteractionStep>(name, title, instruction, part, panelAt);
        Pose("POIView", viewFrom, Quaternion.LookRotation(viewAt - viewFrom, Up), step.transform);

        Set(step, "objectInteractor", Poi);
        SetEnum(step, "endPoiType", (int)PlanarInteractionStep.EndPOIType.NoEnd);
        SetEnum(step, "interactorType", (int)PlanarInteractionStep.InteractorType.Custom);
        SetEnum(step, "stepActivePlane", (int)PlanarInteractionStep.ActivePlane.Front);
        Set(step, "beginPOI", true);
        Set(step, "poiCameraSnapPosition", step.transform.Find("POIView"));
        Set(step, "openCapAutomatically", false);
        step.SequenceGrabbableObjects = new List<GrabbableObject> { grab };
        step.RestrictedKinematicOnStart = true;

        // Close-up parts stay put, out of reach, until their step (PoiAlignedSnap lets the player pick them up then).
        grab.canGrab = false;
        if (grab.rb != null) grab.rb.isKinematic = true;

        var fit = step.gameObject.AddComponent<PoiAlignedSnap>();
        Set(fit, "step", step);
        Set(fit, "zone", zone);
        Set(fit, "part", grab);
        Set(fit, "poiRoot", Poi.transform);
        SetList(fit, "poiPlanes", new Object[] { PoiPlane, PoiBackPlane }.Where(t => t != null).ToArray());
        Set(fit, "partLocalUp", partLocalUp ?? Quaternion.Inverse(zone.snapPoint.rotation) * Up);
        UnityEventTools.AddPersistentListener(step.StepStartEvent, fit.Arm);
        EditorUtility.SetDirty(step);
        return step;
    }

    /// <summary>Points the kept POI prefab at this lab's close-up parts. grabRotation is how each part turns when picked up.</summary>
    public void ConfigurePoi(params (GameObject part, Quaternion grabRotation)[] parts)
    {
        var so = new SerializedObject(Poi);
        SerializedProperty list = so.FindProperty("PlanarObjects");
        list.arraySize = parts.Length;
        for (int i = 0; i < parts.Length; i++)
        {
            SerializedProperty po = list.GetArrayElementAtIndex(i);
            po.FindPropertyRelative("AlignmentObject").objectReferenceValue = parts[i].part;
            po.FindPropertyRelative("AlignmentPosition").vector3Value = parts[i].part.transform.position;
            po.FindPropertyRelative("AlignmentRotation").vector3Value = parts[i].part.transform.eulerAngles;
            po.FindPropertyRelative("AlignmentOffset").vector3Value = Vector3.zero;
            po.FindPropertyRelative("IsKinematic").boolValue = true;
            po.FindPropertyRelative("ManipulationType").enumValueIndex = (int)PlanarObject.ManipulateType.ManualRotation;
            po.FindPropertyRelative("defaultRotationEulers").vector3Value = parts[i].grabRotation.eulerAngles;
        }
        so.FindProperty("BackPlanarObjects").arraySize = 0;
        so.FindProperty("FillColliders").arraySize = 0;
        so.FindProperty("planeAxis").enumValueIndex = Mathf.Abs(Fwd.x) > 0.5f
            ? (int)PlanarObjectInteractor.PlaneAxis.ZY : (int)PlanarObjectInteractor.PlaneAxis.XY;
        so.FindProperty("rotationMode").enumValueIndex = (int)PlanarObjectInteractor.RotationMode.ZAxis;
        so.FindProperty("poiAreaDepth").floatValue = 0.07f;
        so.FindProperty("poiAreaWidth").floatValue = 1.5f;
        so.FindProperty("debugAutoStartPOI").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>Sets the scene's sequence to these steps, in order, all completeType Instant. Call it last.</summary>
    public void FinishSteps(params SequenceStep[] steps)
    {
        foreach (SequenceStep s in steps)
            SetEnum(s, "completeType", (int)SequenceStep.CompleteType.Instant);
        var sequence = Object.FindAnyObjectByType<SceneSequenceManager>(FindObjectsInactive.Include);
        if (sequence == null) throw new System.Exception("no SceneSequenceManager in the scene");
        SetList(sequence, "steps", steps);
        SetList(sequence, "devStepsAutoComplete", new Object[0]);
        Log($"{steps.Length} steps: " + string.Join(", ", steps.Select(s => s.name)));
    }

    // ================================================================== motion helpers (existing scripts)

    /// <summary>
    /// A HingeController on `host` that turns `part` by `degrees` about the part's local `axis` on each ToggleHinges().
    /// The axis is snapped to the nearest of HingeController's six directions.
    /// </summary>
    public static HingeController Hinge(GameObject host, Transform part, Vector3 localAxis, float degrees, float speed = 180f)
    {
        var hc = host.AddComponent<HingeController>();
        Vector3 a = localAxis.normalized;
        var dirs = new (HingeController.HingeDirection d, Vector3 v)[]
        {
            (HingeController.HingeDirection.Left, Vector3.up), (HingeController.HingeDirection.Right, Vector3.down),
            (HingeController.HingeDirection.Up, Vector3.left), (HingeController.HingeDirection.Down, Vector3.right),
            (HingeController.HingeDirection.Forward, Vector3.forward), (HingeController.HingeDirection.Back, Vector3.back),
        };
        var best = dirs.OrderByDescending(x => Vector3.Dot(x.v, a)).First();
        hc.hinges = new List<HingeController.Hinge> { new() { hingeTransform = part, direction = best.d, openAngle = degrees, closeAngle = 0f } };
        hc.rotationSpeed = speed;
        EditorUtility.SetDirty(hc);
        return hc;
    }

    /// <summary>
    /// A PourAction on `container` (one per pour). Liquids are meshes with their pivot at the bottom (local Y scale = level).
    /// Leave poses null for a pour that doesn't move the container (e.g. a burette draining).
    /// </summary>
    public static PourAction Pour(GameObject container, Transform pourPose, Transform setDownPose, Transform sourceLiquid,
        float sourceAfter, Transform targetLiquid, float targetAfter, GameObject stream = null, float pourSeconds = 1.5f,
        bool regrabbable = false, float moveSeconds = 0.5f)
    {
        var pour = container.AddComponent<PourAction>();
        Set(pour, "pourPose", pourPose);
        Set(pour, "setDownPose", setDownPose);
        Set(pour, "sourceLiquid", sourceLiquid);
        Set(pour, "sourceLevelAfter", sourceAfter);
        Set(pour, "targetLiquid", targetLiquid);
        Set(pour, "targetLevelAfter", targetAfter);
        Set(pour, "stream", stream);
        Set(pour, "pourSeconds", pourSeconds);
        Set(pour, "moveSeconds", moveSeconds);
        Set(pour, "regrabbable", regrabbable);
        return pour;
    }

    private static void MakeTransparent(Material mat, Color color)
    {
        mat.SetColor("_BaseColor", color);
        mat.color = color;
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    // ================================================================== labkit materials

    /// <summary>
    /// Points every model in spec.modelDirs at this lab's labkit materials: M_&lt;kitName&gt; becomes &lt;root&gt;/Materials/&lt;kitName&gt;.mat
    /// (base colour Assets/Textures/&lt;kitName&gt;_BaseColor.png, occlusion &lt;kitName&gt;_AO.png) and M_&lt;kitName&gt;Glass becomes
    /// &lt;kitName&gt;Glass.mat (clear, transparent). Reimports only models whose remap changed. Call it before spawning models.
    /// </summary>
    public void RemapAtlas(string kitName)
    {
        Material atlas = MakeMaterial(kitName, Color.white, 0f, 0.35f);
        var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/{kitName}_BaseColor.png");
        if (baseMap == null) Log($"RemapAtlas: no Assets/Textures/{kitName}_BaseColor.png");
        atlas.SetTexture("_BaseMap", baseMap);
        atlas.mainTexture = baseMap;
        atlas.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/{kitName}_AO.png"));
        ApplyMetallicSmoothness(atlas, kitName);
        Material glass = MakeMaterial(kitName + "Glass", new Color(0.85f, 0.95f, 1f, 0.18f), 0f, 0.92f, true);

        var atlasId = new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_" + kitName);
        var glassId = new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_" + kitName + "Glass");
        string[] dirs = (spec.modelDirs ?? new string[0]).Select(d => d.TrimEnd('/')).Where(AssetDatabase.IsValidFolder).ToArray();
        if (dirs.Length == 0) return;
        foreach (string guid in AssetDatabase.FindAssets("t:Model", dirs))
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
            var map = importer.GetExternalObjectMap();
            if (map.TryGetValue(atlasId, out Object a) && a == atlas && map.TryGetValue(glassId, out Object g) && g == glass) continue;
            importer.AddRemap(atlasId, atlas);
            importer.AddRemap(glassId, glass);
            importer.SaveAndReimport();
        }
    }

    /// <summary>
    /// The model export includes Assets/Textures/&lt;kitName&gt;_MetallicSmoothness.png (R metallic, A smoothness).
    /// Puts it on the atlas material as URP Lit's metallic map (linear texture, smoothness scale 1). No map: plain 0.35 gloss.
    /// </summary>
    public static void ApplyMetallicSmoothness(Material atlas, string kitName)
    {
        string msPath = $"Assets/Textures/{kitName}_MetallicSmoothness.png";
        if (AssetImporter.GetAtPath(msPath) is TextureImporter msImporter && msImporter.sRGBTexture)
        {
            msImporter.sRGBTexture = false;
            msImporter.SaveAndReimport();
        }
        var msMap = AssetDatabase.LoadAssetAtPath<Texture2D>(msPath);
        atlas.SetTexture("_MetallicGlossMap", msMap);
        if (msMap != null)
        {
            atlas.EnableKeyword("_METALLICSPECGLOSSMAP");
            atlas.SetFloat("_Metallic", 1f);
            atlas.SetFloat("_Smoothness", 1f);     // URP Lit scales the map's alpha by this
        }
        else
        {
            atlas.DisableKeyword("_METALLICSPECGLOSSMAP");
            atlas.SetFloat("_Metallic", 0f);
            atlas.SetFloat("_Smoothness", 0.35f);
        }
        EditorUtility.SetDirty(atlas);
    }

    /// <summary>Re-applies the baked metallic/smoothness maps to every labkit atlas material, without rebuilding scenes.</summary>
    [MenuItem("Tools/Labs/Apply Labkit Metal-Gloss Maps")]
    public static void ApplyAllMetallicSmoothness()
    {
        int n = 0;
        foreach (string texGuid in AssetDatabase.FindAssets("_MetallicSmoothness t:Texture2D", new[] { "Assets/Textures" }))
        {
            string kitName = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(texGuid)).Replace("_MetallicSmoothness", "");
            var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/{kitName}_BaseColor.png");
            foreach (string matGuid in AssetDatabase.FindAssets("t:Material"))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(matGuid));
                if (mat == null || !mat.HasProperty("_BaseMap") || mat.GetTexture("_BaseMap") != baseMap || baseMap == null) continue;
                ApplyMetallicSmoothness(mat, kitName);
                Debug.Log($"[Labkit] metal-gloss map on {AssetDatabase.GUIDToAssetPath(matGuid)}");
                n++;
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Labkit] metal-gloss maps applied to {n} material(s)");
    }

    // ================================================================== small builders

    public Material MakeMaterial(string name, Color color, float metallic = 0f, float smoothness = 0.5f,
        bool transparent = false, Color? emission = null)
    {
        string path = $"{spec.root}/Materials/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.color = color;
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        if (transparent) MakeTransparent(mat, color);
        if (emission.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission.Value);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    public GameObject Block(string name, Transform parent, Vector3 position, Vector3 scale, Material mat, Quaternion? rotation = null,
        PrimitiveType type = PrimitiveType.Cube, bool collider = true)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, rotation ?? Rig.rotation);
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    /// <summary>World-space text (notebook rows, labels). Inactive rows can be revealed with SetActive from a click.</summary>
    public static TextMeshPro Text(string name, Transform parent, Vector3 position, Quaternion rotation, string body,
        Vector2 size, float maxFont = 0.12f, bool active = true)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.rectTransform.sizeDelta = size;
        go.transform.SetPositionAndRotation(position, rotation);
        tmp.text = body;
        tmp.alignment = TextAlignmentOptions.Left;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 0.02f;
        tmp.fontSizeMax = maxFont;
        tmp.color = new Color(0.1f, 0.15f, 0.55f);
        go.SetActive(active);
        return tmp;
    }

    /// <summary>Sizes a box collider (in the object's local space) around all its renderers.</summary>
    public static void FitBox(GameObject go, BoxCollider box, float scale)
    {
        Bounds local = new Bounds();
        bool first = true;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            Bounds b = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = go.transform.InverseTransformPoint(corner);
                if (first) { local = new Bounds(p, Vector3.zero); first = false; }
                else local.Encapsulate(p);
            }
        }
        box.center = local.center;
        box.size = local.size * scale;
    }

    public static void SetMaterial(GameObject go, string childName, Material mat)
    {
        Transform t = childName == null ? go.transform : Child(go, childName);
        var r = t.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = mat;
    }

    // ================================================================== serialized-field setters

    public static void Set(Object target, string field, object value)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) throw new System.Exception($"{target.GetType().Name} has no field '{field}'.");
        switch (value)
        {
            case null: p.objectReferenceValue = null; break;
            case Object o: p.objectReferenceValue = o; break;
            case float f: p.floatValue = f; break;
            case int i: p.intValue = i; break;
            case bool b: p.boolValue = b; break;
            case Vector3 v: p.vector3Value = v; break;
            case string s: p.stringValue = s; break;
            case Color c: p.colorValue = c; break;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    public static void SetEnum(Object target, string field, int index)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).enumValueIndex = index;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    public static void SetList(Object target, string field, Object[] items)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        p.arraySize = items.Length;
        for (int i = 0; i < items.Length; i++)
            p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
