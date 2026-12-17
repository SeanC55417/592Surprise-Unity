using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds Assets/Scenes/PumpStation.unity: a copy of MttAssay with the MTT props and steps removed,
/// the PumpRig models assembled into a pump station, and the 16 lab steps wired up.
/// The steps mix a walk-in trigger, grab-and-snap (valve tag, drip tray, log clipboard), a POI close-up
/// (grab, move and turn the discharge gauge onto its tap with Q/E) and clicks on the valves, gauges and buttons.
/// Menu: Tools > Pump Station > Build Scene. Safe to run again; it rebuilds the scene from MttAssay each time.
/// It never bakes lighting.
///
/// The PumpRig FBX files come from Assets/Models/PumpRig. Their sockets (Socket_In, Socket_Out...) are used
/// to bolt the pipe run together, so the layout follows the models if they are re-exported.
/// </summary>
public static class PumpStationSceneBuilder
{
    private const string Root = "Assets/PumpStation";
    private const string ScenePath = "Assets/Scenes/PumpStation.unity";
    private const string SourceScenePath = "Assets/Scenes/MttAssay.unity";
    private const string ModelDir = "Assets/Models/PumpRig/";
    private const string PumpModelPath = "Assets/Models/CentrifugalPump.fbx";
    private const string StudyConfigPath = "Assets/Resources/StudyConfig.asset";

    // Infrastructure kept from the MttAssay copy (everything else at the root is MTT-specific and removed).
    private static readonly HashSet<string> KeepRoots = new()
    {
        "XR Interaction Setup (MP Variant)", "XRI Network Game Manager", "NetworkManager_VR_Mutliplayer_Template",
        "===== Managers =====", "Managers", "===== Lighting ========", "Directional Light",
        "===== Garden Lighting =====", "=== Sequence Objects ====", "====== Steps =======",
        "EventSystem", "Cinemachine", "LoadingScreen", "Floating Display", "GrabbedShadow", "Confetti_PS",
        "POI", "PC_Player", "LabRoom", "LabRoom 1",
    };

    // Blender-space unit axes of the PumpRig models, expressed in an FBX root's local space (see ReadAxes).
    private static Vector3 _bx, _by, _bz;
    private static float _unitsPerMeter = 1f;

    [MenuItem("Tools/Pump Station/Build Scene")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("Rebuild Pump Station?",
                $"{ScenePath} already exists. Rebuild it from MttAssay? Hand edits to that scene will be lost.",
                "Rebuild", "Cancel"))
            return;

        EnsureFolder("Assets/Scenes");
        EnsureFolder(Root + "/Materials");
        AssetDatabase.DeleteAsset(ScenePath);
        if (!AssetDatabase.CopyAsset(SourceScenePath, ScenePath))
        {
            Debug.LogError($"Pump Station: could not copy {SourceScenePath}.");
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        // MttAssay's baked lightmaps and probes would show shadows of furniture that is no longer here.
        Lightmapping.lightingDataAsset = null;

        BuildLog.Begin();
        try
        {
            ReadAxes();
            new Builder(scene).Run();
        }
        catch (System.Exception e)
        {
            BuildLog.Write("FAILED: " + e);
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Pump Station build failed", e.Message + "\n\nDetails are in Assets/PumpStation/BuildLog.txt.", "OK");
            return;
        }
        finally
        {
            BuildLog.Save();
        }

        BakePrep.PrepareScene(scene, line => Debug.Log("Pump Station bake prep:" + line));
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        RegisterScene();
        AddStudyConfigEntry();
        AssetDatabase.SaveAssets();

        Debug.Log("Pump Station: scene built at " + ScenePath + ". Lighting was not baked. See Assets/PumpStation/README.md.");
    }

    /// <summary>Progress notes written to Assets/PumpStation/BuildLog.txt, so a failed build can be diagnosed from the file.</summary>
    private static class BuildLog
    {
        private static readonly System.Text.StringBuilder Lines = new();

        public static void Begin()
        {
            Lines.Clear();
            Write("Build started " + System.DateTime.Now + ", Unity " + Application.unityVersion);
        }

        public static void Write(string line)
        {
            Lines.AppendLine(line);
        }

        public static void Save()
        {
            System.IO.File.WriteAllText(Root + "/BuildLog.txt", Lines.ToString());
        }
    }

    // ------------------------------------------------------------------ project registration

    private static void RegisterScene()
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == ScenePath)) return;
        scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static void AddStudyConfigEntry()
    {
        var config = AssetDatabase.LoadAssetAtPath<StudyConfig>(StudyConfigPath);
        if (config == null)
        {
            Debug.LogWarning("Pump Station: no StudyConfig at " + StudyConfigPath + "; add the lab by hand.");
            return;
        }

        StudyLab lab = config.Find("PumpStation");
        if (lab == null)
        {
            lab = new StudyLab();
            config.labs.Add(lab);
        }

        lab.sceneName = "PumpStation";
        lab.displayName = "Pump & Valve Station";
        lab.triggerStepName = "09_StartPump";
        lab.surpriseTargetName = "PumpBody";
        EditorUtility.SetDirty(config);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    // ------------------------------------------------------------------ Blender -> Unity axes

    /// <summary>
    /// Measures how Blender's X/Y/Z axes land in an imported PumpRig model, from part positions whose Blender
    /// coordinates are defined by the model sockets. This keeps the layout right whatever the FBX axis settings are.
    /// </summary>
    private static void ReadAxes()
    {
        GameObject valve = Spawn("GateValve", null);
        GameObject station = Spawn("StartStopStation", null);

        Vector3 outLocal = valve.transform.InverseTransformPoint(Child(valve, "Socket_Out").position);
        Vector3 start = station.transform.InverseTransformPoint(Child(station, "StartStopStation_Button_Start").position);
        Vector3 stop = station.transform.InverseTransformPoint(Child(station, "StartStopStation_Button_Stop").position);

        _bx = outLocal.normalized;              // Socket_Out is at Blender (+0.178, 0, 0)
        _bz = (start - stop).normalized;        // Start is 0.07 m above Stop in Blender Z
        _by = (-(start + stop) * 0.5f).normalized; // buttons sit at Blender Y = -0.093
        _unitsPerMeter = outLocal.magnitude / 0.178f;

        Object.DestroyImmediate(valve);
        Object.DestroyImmediate(station);

        BuildLog.Write($"Blender axes in model space X={_bx} Y={_by} Z={_bz} units/m={_unitsPerMeter}");
    }

    private static Vector3 B(Vector3 blender) => blender.x * _bx + blender.y * _by + blender.z * _bz;

    /// <summary>World position of a point given in a model's Blender coordinates (metres).</summary>
    private static Vector3 BPoint(GameObject model, Vector3 blender) => model.transform.TransformPoint(B(blender) * _unitsPerMeter);

    /// <summary>A Blender-space direction of a model, expressed in the local space of one of its parts.</summary>
    private static Vector3 BLocalDir(GameObject model, Transform part, Vector3 blender) =>
        part.InverseTransformDirection(model.transform.TransformDirection(B(blender))).normalized;

    // ------------------------------------------------------------------ helpers shared with Builder

    private static GameObject Spawn(string model, Transform parent)
    {
        string path = model == "CentrifugalPump" ? PumpModelPath : ModelDir + model + ".fbx";
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) throw new System.Exception("Pump Station: missing model " + path);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    private static Transform Child(GameObject go, string name)
    {
        Transform found = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        if (found == null)
            throw new System.Exception($"Pump Station: {go.name} has no child '{name}'. Children: " +
                                       string.Join(", ", go.GetComponentsInChildren<Transform>(true).Select(t => t.name)));
        return found;
    }

    /// <summary>Rotates a model so Blender direction a points along world wa, and Blender direction c along wc (as near as possible).</summary>
    private static void Align(GameObject go, Vector3 a, Vector3 wa, Vector3 c, Vector3 wc)
    {
        Vector3 a0 = go.transform.TransformDirection(B(a));
        Vector3 c0 = go.transform.TransformDirection(B(c));
        Quaternion q = Quaternion.LookRotation(wa, wc) * Quaternion.Inverse(Quaternion.LookRotation(a0, c0));
        go.transform.rotation = q * go.transform.rotation;
    }

    private static void SnapSocket(GameObject go, string socket, Vector3 worldTarget)
    {
        go.transform.position += worldTarget - SocketPosition(go, socket);
    }

    // Blender positions of the PumpRig sockets. Unity drops some empty sockets on import
    // (AirCock's Socket_Mount went missing), so a missing socket falls back to its known position.
    private static readonly Dictionary<string, Vector3> KnownSockets = new()
    {
        { "Socket_In", Vector3.zero }, { "Socket_Mount", Vector3.zero }, { "Socket_Wall", Vector3.zero },
        { "Spool_250/Socket_Out", new Vector3(0.25f, 0f, 0f) },
        { "Spool_500/Socket_Out", new Vector3(0.5f, 0f, 0f) },
        { "Spool_1000/Socket_Out", new Vector3(1f, 0f, 0f) },
        { "Spool_GaugeTap_500/Socket_Out", new Vector3(0.5f, 0f, 0f) },
        { "Spool_GaugeTap_500/Socket_Gauge", new Vector3(0.25f, 0f, 0.048f) },
        { "GateValve/Socket_Out", new Vector3(0.178f, 0f, 0f) },
        { "SightFlowIndicator/Socket_Out", new Vector3(0.2f, 0f, 0f) },
        { "Elbow90/Socket_Out", new Vector3(0.165f, 0.165f, 0f) },
    };

    private static Vector3 SocketPosition(GameObject go, string socket)
    {
        Transform found = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == socket);
        if (found != null) return found.position;

        string model = PrefabUtility.GetCorrespondingObjectFromSource(go) is GameObject src ? src.name : go.name;
        if (KnownSockets.TryGetValue(model + "/" + socket, out Vector3 b) || KnownSockets.TryGetValue(socket, out b))
        {
            BuildLog.Write($"{go.name} ({model}) has no {socket}; using its Blender position {b}");
            return BPoint(go, b);
        }
        return Child(go, socket).position; // throws with the child list
    }

    // ------------------------------------------------------------------ the build

    private class Builder
    {
        private readonly Scene _scene;
        private Transform _rig;           // origin at floor under the pump; +Z points away from the player
        private Vector3 _right, _up, _fwd;
        private float _floorY;

        private Material _concrete, _steel, _tank, _water, _desk, _tagPlate;

        // parts the steps need
        private GameObject _pump, _pumpBody, _airCock, _valveA, _valveB, _gaugeS, _gaugeD, _station, _clipboard, _sight;
        private GameObject _dischargeRun, _tagB;
        private Vector3 _postBase, _deskPos;

        // parts the player carries (grab and snap, or the POI close-up)
        private GameObject _gaugeDKit, _tray;
        private GrabbableObject _gaugeDGrab, _tagBGrab, _trayGrab, _clipGrab;
        private SnapZoneNew _gaugeDZone, _tagBZone, _trayZone, _clipZone;
        private Quaternion _gaugeDPoiGrab;
        private Material _snapMaterial;
        private GameObject _snapParticles;
        private AudioClip _snapAudio;
        private PlanarObjectInteractor _poi; // the POI prefab kept from MttAssay (close-up grab, move and rotate)
        private Transform _poiPlane, _poiBackPlane;
        private PumpStationController _controller;
        private PumpLogSheet _log;
        private ValveHandwheel _valveAWheel, _valveBWheel;
        private PrimingVent _vent;
        private GameObject _anchorTemplate;
        private Transform _stepsRoot;
        private Collider _playerCollider;
        private Transform _player;
        private Transform _room;          // StandardLabRoom furniture kept from MttAssay

        public Builder(Scene scene) => _scene = scene;

        public void Run()
        {
            BuildLog.Write("cleaning scene"); CleanScene();
            BuildLog.Write("materials"); MakeMaterials();
            BuildLog.Write("placing station"); PlaceRig();
            BuildLog.Write("building rig"); BuildRig();
            BuildLog.Write("loose parts"); BuildLooseParts();
            BuildLog.Write("clearing room around the station"); StandardLabRoom.ClearAround(_room, _rig, _player, 1.5f, BuildLog.Write);
            BuildLog.Write("building steps"); BuildSteps();
            LabScaler.Apply(_rig, _stepsRoot, _room, _player, _poi, 0.5f, BuildLog.Write);
            BuildLog.Write("done");
        }

        // ---------------------------------------------------------- scene cleanup

        private void CleanScene()
        {
            // MttAssay's snap zones give the look and sound the player knows; keep them for the new zones.
            SnapZoneNew snapTemplate = Object.FindObjectsByType<SnapZoneNew>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(z => z.gameObject.scene == _scene);
            if (snapTemplate != null)
            {
                var snapSo = new SerializedObject(snapTemplate);
                _snapMaterial = snapSo.FindProperty("SnapMaterial").objectReferenceValue as Material;
                _snapParticles = snapSo.FindProperty("onSnapParticlePrefab").objectReferenceValue as GameObject;
                _snapAudio = snapSo.FindProperty("onSnapAudioClip").objectReferenceValue as AudioClip;
            }
            BuildLog.Write($"snap zone look from {(snapTemplate != null ? snapTemplate.name : "nothing")}: material={_snapMaterial}, particles={_snapParticles}, audio={_snapAudio}");
            if (_snapParticles == null)
                Debug.LogWarning("Pump Station: no snap particle prefab found. SnapZoneNew only snaps once it has one, so set onSnapParticlePrefab on the Zone_ objects.");

            var removed = new List<string>();
            foreach (GameObject root in _scene.GetRootGameObjects())
            {
                if (KeepRoots.Contains(root.name) || StandardLabRoom.IsFurniture(root.name)) continue;
                removed.Add(root.name);
                Object.DestroyImmediate(root);
            }
            BuildLog.Write("removed: " + string.Join(", ", removed));
            _room = StandardLabRoom.Keep(_scene, BuildLog.Write);

            _stepsRoot = _scene.GetRootGameObjects().First(r => r.name == "====== Steps =======").transform;
            UIAnchorPoint template = _stepsRoot.GetComponentsInChildren<UIAnchorPoint>(true).FirstOrDefault();
            if (template != null)
            {
                _anchorTemplate = Object.Instantiate(template.gameObject);
                _anchorTemplate.name = "UIAnchorPoint";
                _anchorTemplate.SetActive(false);
            }
            else
            {
                Debug.LogWarning("Pump Station: no UIAnchorPoint found to copy; step anchors will be plain transforms.");
            }

            for (int i = _stepsRoot.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(_stepsRoot.GetChild(i).gameObject);

            var player = Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
            if (player != null)
            {
                GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(player.gameObject);
                _player = root != null ? root.transform : player.transform.root;
                _playerCollider = _player.GetComponentInChildren<CharacterController>(true);
                if (_playerCollider == null)
                    _playerCollider = _player.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => !c.isTrigger);
            }
            if (_player == null) Debug.LogWarning("Pump Station: no PC_Player found.");

            _poi = Object.FindObjectsByType<PlanarObjectInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(p => p.gameObject.scene == _scene);
            if (_poi == null)
                throw new System.Exception("Pump Station: no POI (PlanarObjectInteractor) in the scene. It comes from MttAssay's 'POI' prefab.");
            var poiSo = new SerializedObject(_poi);
            _poiPlane = (poiSo.FindProperty("plane").objectReferenceValue as GameObject)?.transform;
            _poiBackPlane = (poiSo.FindProperty("back_plane").objectReferenceValue as GameObject)?.transform;
            BuildLog.Write($"POI: {_poi.name}, plane={_poiPlane}, back plane={_poiBackPlane}");
        }

        private void MakeMaterials()
        {
            _concrete = MakeMaterial("M_PumpStation_Concrete", new Color(0.62f, 0.62f, 0.6f), 0f, 0.15f);
            _steel = MakeMaterial("M_PumpStation_Steel", new Color(0.55f, 0.57f, 0.6f), 0.8f, 0.45f);
            _tank = MakeMaterial("M_PumpStation_Tank", new Color(0.24f, 0.4f, 0.55f), 0.3f, 0.4f);
            _water = MakeMaterial("M_PumpStation_Water", new Color(0.35f, 0.65f, 0.95f), 0f, 0.9f);
            _desk = MakeMaterial("M_PumpStation_Desk", new Color(0.36f, 0.37f, 0.4f), 0.2f, 0.3f);
            _tagPlate = MakeMaterial("M_PumpStation_Tag", new Color(0.95f, 0.85f, 0.25f), 0f, 0.3f);
        }

        private static Material MakeMaterial(string name, Color color, float metallic, float smoothness)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------------------------------------------------------- where the station goes

        private void PlaceRig()
        {
            Vector3 playerPos = _player != null ? _player.position : Vector3.zero;

            // Use the LabRoom floor the player starts in.
            Bounds floor = new Bounds(playerPos, new Vector3(8f, 0f, 8f));
            float best = float.MaxValue;
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r.gameObject.scene != _scene || r.name != "Floor") continue;
                Vector3 c = r.bounds.ClosestPoint(new Vector3(playerPos.x, r.bounds.center.y, playerPos.z));
                float d = Vector2.Distance(new Vector2(c.x, c.z), new Vector2(playerPos.x, playerPos.z));
                if (d < best) { best = d; floor = r.bounds; }
            }
            _floorY = floor.max.y;
            BuildLog.Write($"floor {floor.size.x:0.0} x {floor.size.z:0.0} m at y={_floorY:0.00}, center {floor.center}, player {playerPos}");

            Vector3 center = new Vector3(floor.center.x, _floorY, floor.center.z);
            Vector3 toCenter = center - new Vector3(playerPos.x, _floorY, playerPos.z);
            _fwd = toCenter.sqrMagnitude > 0.25f ? toCenter.normalized : Vector3.forward;
            // Snap to the room's axes so the pipe runs line up with the walls.
            _fwd = Mathf.Abs(_fwd.x) > Mathf.Abs(_fwd.z) ? new Vector3(Mathf.Sign(_fwd.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(_fwd.z));
            _up = Vector3.up;
            _right = Vector3.Cross(_up, _fwd);

            _rig = new GameObject("PumpStation").transform;
            SceneManager.MoveGameObjectToScene(_rig.gameObject, _scene);
            _rig.SetPositionAndRotation(center, Quaternion.LookRotation(_fwd, _up));

            if (_player != null)
            {
                float halfDepth = Mathf.Abs(Vector3.Dot(floor.extents, new Vector3(Mathf.Abs(_fwd.x), 0, Mathf.Abs(_fwd.z))));
                float distance = Mathf.Clamp(halfDepth - 1.5f, 1.8f, 6.0f); // after the 1.8x scale, ~2 m behind the walk-up trigger
                Vector3 spawn = center - _fwd * distance;
                _player.position = new Vector3(spawn.x, playerPos.y, spawn.z);
                _player.rotation = Quaternion.LookRotation(_fwd, _up);
            }
        }

        private Vector3 P(float x, float y, float z) => _rig.TransformPoint(new Vector3(x, y, z));

        // ---------------------------------------------------------- the rig

        private const float PlinthHeight = 0.3f;

        private void BuildRig()
        {
            var structure = new GameObject("Structure").transform;
            structure.SetParent(_rig, false);
            var piping = new GameObject("Piping").transform;
            piping.SetParent(_rig, false);

            // Concrete plinth under the pump.
            Block("Plinth", structure, P(0f, PlinthHeight / 2f, 0f), new Vector3(0.75f, PlinthHeight, 0.5f), _concrete);

            // PumpBody is the surprise target: the pump-and-motor unit plus its priming cock, so they move together.
            _pumpBody = new GameObject("PumpBody");
            _pumpBody.transform.SetParent(_rig, false);
            _pumpBody.transform.position = P(0f, PlinthHeight, 0f);
            _pumpBody.transform.rotation = _rig.rotation;
            _pump = Spawn("CentrifugalPump", _pumpBody.transform);
            _pump.transform.localPosition = Vector3.zero;
            Align(_pump, Vector3.right, _right, Vector3.forward, _up); // shaft along +X, suction end toward the player's right
            _pump.transform.position += _pumpBody.transform.position - _pump.transform.position;

            _airCock = Spawn("AirCock", _pumpBody.transform);
            Align(_airCock, Vector3.forward, _up, Vector3.down, -_fwd);
            SnapSocket(_airCock, "Socket_Mount", Child(_pump, "Socket_PrimingVent").position);

            // Suction side: pump -> gauge spool -> valve A -> 1 m spool -> supply tank.
            GameObject tapS = Pipe("Spool_GaugeTap_500", "SuctionGaugeSpool", piping, _right, _up, Child(_pump, "Socket_Suction").position);
            _valveA = Pipe("GateValve", "ValveA_Suction", piping, _right, _up, Out(tapS));
            GameObject suctionRun = Pipe("Spool_1000", "SuctionSpool", piping, _right, _up, Out(_valveA));
            _gaugeS = Gauge("SuctionGauge", piping, tapS);

            Vector3 suctionEnd = Out(suctionRun);
            float tankRadius = 0.45f, tankHeight = 1.3f;
            Vector3 tankCenter = suctionEnd + _right * tankRadius;
            tankCenter.y = _floorY + tankHeight / 2f;
            Block("SupplyTank", structure, tankCenter, new Vector3(tankRadius * 2f, tankHeight / 2f, tankRadius * 2f), _tank, PrimitiveType.Cylinder);
            Post("SuctionSupport", structure, Vector3.Lerp(Out(_valveA), suctionEnd, 0.5f));

            // Discharge side: up from the pump, elbow over toward the motor end, gauge spool -> valve B -> sight glass -> down to the floor.
            Vector3 discharge = Child(_pump, "Socket_Discharge").position;
            GameObject riser = Pipe("Spool_250", "DischargeRiser", piping, _up, _fwd, discharge);
            GameObject elbowUp = Elbow("DischargeElbow", piping, _up, -_right, Out(riser));
            GameObject tapD = Pipe("Spool_GaugeTap_500", "DischargeGaugeSpool", piping, -_right, _up, Out(elbowUp));
            _valveB = Pipe("GateValve", "ValveB_Discharge", piping, -_right, _up, Out(tapD));
            _sight = Pipe("SightFlowIndicator", "SightFlowIndicator", piping, -_right, _up, Out(_valveB));
            GameObject run = Pipe("Spool_500", "DischargeSpool", piping, -_right, _up, Out(_sight));
            _dischargeRun = run;
            GameObject elbowDown = Elbow("DischargeElbowDown", piping, -_right, -_up, Out(run));
            GameObject drop = Pipe("Spool_500", "DischargeDrop", piping, -_up, _fwd, Out(elbowDown));
            _gaugeD = Gauge("DischargeGauge", piping, tapD);

            Vector3 dropEnd = Out(drop);
            float toFloor = dropEnd.y - _floorY;
            if (toFloor > 0.02f)
            {
                var stub = Block("DischargeReturn", piping, dropEnd - _up * (toFloor / 2f), new Vector3(0.0604f, toFloor / 2f, 0.0604f), _steel, PrimitiveType.Cylinder);
                Object.DestroyImmediate(stub.GetComponent<Collider>());
            }
            Block("FloorSleeve", structure, new Vector3(dropEnd.x, _floorY + 0.01f, dropEnd.z), new Vector3(0.2f, 0.02f, 0.2f), _concrete);

            // Start/stop station on a post at the far left, facing the player.
            Vector3 leftEnd = dropEnd - _right * 0.55f;
            Vector3 postBase = new Vector3(leftEnd.x, _floorY, leftEnd.z) - _fwd * 0.15f;
            Block("ControlPost", structure, postBase + _up * 0.65f, new Vector3(0.08f, 1.3f, 0.08f), _steel);
            _postBase = postBase;
            _station = Spawn("StartStopStation", _rig);
            _station.name = "StartStopStation";
            Align(_station, Vector3.forward, _up, Vector3.down, -_fwd);
            SnapSocket(_station, "Socket_Wall", postBase + _up * 1.25f - _fwd * 0.04f);

            // Log desk with the clipboard, front right.
            Vector3 deskPos = P(1.25f, 0f, -1.0f);
            _deskPos = deskPos;
            Block("LogDesk", structure, deskPos + _up * 0.45f, new Vector3(0.7f, 0.9f, 0.45f), _desk);
            _clipboard = Spawn("Clipboard", _rig);
            _clipboard.name = "Clipboard";
            Align(_clipboard, Vector3.forward, _up, Vector3.up, _fwd);
            _clipboard.transform.position += (deskPos + _up * 0.901f - _fwd * 0.12f) - _clipboard.transform.position;

            // Labels so "valve A" and "valve B" are unambiguous.
            Tag("Tag_ValveA", "VALVE A\nSUCTION", Child(_valveA, "GateValve_Handwheel").position + _up * 0.14f);
            _tagB = Tag("Tag_ValveB", "VALVE B\nDISCHARGE", Child(_valveB, "GateValve_Handwheel").position + _up * 0.14f);
            Tag("Tag_SuctionGauge", "SUCTION", BPoint(_gaugeS, new Vector3(0f, 0f, 0.068f)) + _up * 0.075f);
            Tag("Tag_DischargeGauge", "DISCHARGE", BPoint(_gaugeD, new Vector3(0f, 0f, 0.068f)) + _up * 0.075f);

            BuildLog.Write("wiring moving parts");
            WireBehaviour();
        }

        private static Vector3 Out(GameObject go) => SocketPosition(go, "Socket_Out");

        private GameObject Pipe(string model, string name, Transform parent, Vector3 flow, Vector3 up, Vector3 inlet)
        {
            GameObject go = Spawn(model, parent);
            go.name = name;
            Align(go, Vector3.right, flow, Vector3.forward, up);
            SnapSocket(go, "Socket_In", inlet);
            return go;
        }

        private GameObject Elbow(string name, Transform parent, Vector3 flowIn, Vector3 flowOut, Vector3 inlet)
        {
            GameObject go = Spawn("Elbow90", parent);
            go.name = name;
            Align(go, Vector3.right, flowIn, Vector3.up, flowOut);
            SnapSocket(go, "Socket_In", inlet);
            return go;
        }

        private GameObject Gauge(string name, Transform parent, GameObject tapSpool)
        {
            GameObject go = Spawn("PressureGauge", parent);
            go.name = name;
            Align(go, Vector3.forward, _up, Vector3.down, -_fwd); // dial (Blender -Y) toward the player
            SnapSocket(go, "Socket_Mount", SocketPosition(tapSpool, "Socket_Gauge"));
            return go;
        }

        private GameObject Block(string name, Transform parent, Vector3 position, Vector3 scale, Material mat, PrimitiveType type = PrimitiveType.Cube)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, _rig.rotation);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }

        private void Post(string name, Transform parent, Vector3 pipeCenter)
        {
            float height = pipeCenter.y - 0.0302f - _floorY;
            Block(name, parent, new Vector3(pipeCenter.x, _floorY + height / 2f, pipeCenter.z), new Vector3(0.06f, height / 2f, 0.06f), _steel, PrimitiveType.Cylinder);
            Block(name + "_Base", parent, new Vector3(pipeCenter.x, _floorY + 0.01f, pipeCenter.z), new Vector3(0.18f, 0.02f, 0.18f), _steel);
        }

        private GameObject Tag(string name, string text, Vector3 position)
        {
            GameObject plate = Block(name, _rig, position, new Vector3(0.2f, 0.075f, 0.004f), _tagPlate);
            Object.DestroyImmediate(plate.GetComponent<Collider>());
            GameObjectUtility.SetStaticEditorFlags(plate, 0);
            TextMeshPro label = Label(name + "_Text", text, position - _fwd * 0.0025f, plate.transform, 0.18f, 0.06f);
            label.transform.localScale = new Vector3(1f / plate.transform.localScale.x, 1f / plate.transform.localScale.y, 1f / plate.transform.localScale.z);
            return plate;
        }

        private TextMeshPro Label(string name, string text, Vector3 position, Transform parent = null, float width = 0.22f, float height = 0.07f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : _rig, false);
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.rectTransform.sizeDelta = new Vector2(width, height);
            go.transform.SetPositionAndRotation(position, _rig.rotation);
            tmp.text = text;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.05f;
            tmp.fontSizeMax = 0.6f;
            tmp.color = new Color(0.08f, 0.08f, 0.08f);
            tmp.fontStyle = FontStyles.Bold;
            return tmp;
        }

        // ---------------------------------------------------------- moving parts and routine behaviour

        private void WireBehaviour()
        {
            // Surprise target: the Blender clip makes the pump sputter, hop and puff a
            // smoke ring off the motor, then sit back down exactly where it was.
            var surprise = _pumpBody.AddComponent<SurpriseAnimation>();
            Transform hop = SurpriseRig.Attach(surprise, "Assets/Models/PumpRig/PumpSurprise.fbx", _pump.transform,
                                               new[] { _pump.transform, _airCock.transform });
            Transform ring = hop.parent.Find("SmokeRing");
            if (ring != null && ring.TryGetComponent(out MeshRenderer ringRenderer))
                ringRenderer.sharedMaterial = MakeMaterial("M_PumpStation_Smoke", new Color(0.88f, 0.88f, 0.86f), 0f, 0.1f);

            _valveAWheel = Valve(_valveA, 3f);
            _valveBWheel = Valve(_valveB, 5f); // slower: "open the discharge valve slowly"

            var needleS = Needle(_gaugeS);
            var needleD = Needle(_gaugeD);

            Transform paddle = Child(_sight, "SightFlowIndicator_Paddle");
            var spin = paddle.gameObject.AddComponent<SpinController>();
            spin.spinAxis = SpinController.SpinAxis.Z;
            spin.speed = 0f;

            _controller = _rig.gameObject.AddComponent<PumpStationController>();
            Set(_controller, "suctionValve", _valveAWheel);
            Set(_controller, "dischargeValve", _valveBWheel);
            Set(_controller, "suctionGauge", needleS);
            Set(_controller, "dischargeGauge", needleD);
            Set(_controller, "flowPaddle", spin);

            // Priming vent: quarter turn of the tee handle, water shows at the spout, closes again.
            // A thin trickle under the spout (spout tip is at Blender (0.016, 0, 0.025) on the AirCock).
            var water = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            water.name = "PrimingWater";
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.GetComponent<Renderer>().sharedMaterial = _water;
            water.transform.SetParent(_pumpBody.transform, true);
            water.transform.SetPositionAndRotation(BPoint(_airCock, new Vector3(0.019f, 0f, 0.008f)), _rig.rotation);
            water.transform.localScale = new Vector3(0.006f, 0.02f, 0.006f);
            water.SetActive(false);

            _vent = _airCock.AddComponent<PrimingVent>();
            Transform handle = Child(_airCock, "AirCock_Handle");
            Set(_vent, "handle", handle);
            Set(_vent, "localAxis", BLocalDir(_airCock, handle, Vector3.forward));
            Set(_vent, "waterShowing", water);
            var ventBox = _airCock.AddComponent<BoxCollider>();
            ventBox.size = ventBox.size * 2.5f;

            // Push buttons.
            foreach (string button in new[] { "StartStopStation_Button_Start", "StartStopStation_Button_Stop" })
            {
                Transform cap = Child(_station, button);
                var press = cap.gameObject.AddComponent<PushButtonPress>();
                Set(press, "localPressDirection", BLocalDir(_station, cap, Vector3.up)); // front is Blender -Y, so in is +Y
                var box = cap.gameObject.AddComponent<BoxCollider>();
                box.size = box.size * 1.6f;
            }

            // Clipboard log sheet cells (first row of the printed table).
            _log = _clipboard.AddComponent<PumpLogSheet>();
            Set(_log, "station", _controller);
            float rowY = 0.233f - 0.0145f * 1.5f;
            string[] cells = { "timeCell", "suctionCell", "dischargeCell", "flowCell", "initialsCell" };
            float[] cellX = { -0.082f, -0.045f, -0.003f, 0.038f, 0.078f };
            float[] cellW = { 0.032f, 0.042f, 0.042f, 0.040f, 0.040f };
            for (int i = 0; i < cells.Length; i++)
            {
                Vector3 p = BPoint(_clipboard, new Vector3(cellX[i], rowY, 0.0042f));
                TextMeshPro cell = Label("Log_" + cells[i], "--", p, _clipboard.transform, cellW[i] * 0.9f, 0.011f);
                Vector3 pageUp = _clipboard.transform.TransformDirection(B(Vector3.up));
                Vector3 intoBoard = _clipboard.transform.TransformDirection(B(Vector3.back));
                cell.transform.rotation = Quaternion.LookRotation(intoBoard, pageUp);
                cell.color = new Color(0.1f, 0.15f, 0.55f);
                cell.fontStyle = FontStyles.Normal;
                Set(_log, cells[i], cell);
            }
            // Gauges are clicked as a whole. The discharge gauge and the clipboard get theirs in BuildLooseParts.
            _gaugeS.AddComponent<BoxCollider>();
        }

        // ---------------------------------------------------------- parts the player carries

        /// <summary>
        /// The discharge gauge (fitted in a POI close-up), the valve B tag, a drip tray and the log clipboard. Each gets a
        /// snap zone at the pose BuildRig gave it, then moves to where it starts.
        /// </summary>
        private void BuildLooseParts()
        {
            // Discharge gauge: wrapped in a root whose rotation is the station's yaw, so in the close-up Q/E turn it in the
            // view plane. The zone is where BuildRig put it, on the tap. It starts lying on its back on the discharge pipe,
            // at the same depth, dial up.
            _gaugeDKit = Wrap(_gaugeD, "DischargeGauge");
            _gaugeDGrab = Grabbable(_gaugeDKit, "Discharge pressure gauge", true);
            _gaugeDZone = Zone("Zone_DischargeGauge", _gaugeDKit, _gaugeDGrab, _rig);
            Vector3 assembled = _gaugeDKit.transform.position;
            Vector3 runCenter = Vector3.Lerp(SocketPosition(_dischargeRun, "Socket_In"), Out(_dischargeRun), 0.5f);
            Vector3 onPipe = runCenter + _fwd * Vector3.Dot(assembled - runCenter, _fwd);
            RestOn(_gaugeDKit, Quaternion.AngleAxis(90f, _right) * _rig.rotation, onPipe, runCenter.y + 0.0302f);
            _gaugeDPoiGrab = Quaternion.AngleAxis(180f, _fwd) * _rig.rotation; // upright in the view plane but upside down
            _gaugeDGrab.canGrab = false; // PoiAlignedSnap allows it when its step starts

            // Valve B tag: hung above the handwheel; starts flat on the desk.
            var tagBox = _tagB.AddComponent<BoxCollider>();
            tagBox.size = Vector3.one;
            _tagBGrab = Grabbable(_tagB, "VALVE B tag", false);
            _tagBGrab.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _tagBGrab.belowHeightThreshold = true;
            _tagBGrab.heightThreshold = _floorY + 0.2f;
            _tagBGrab.onFloorDurationUntilRespawn = 0.05f;
            _tagBZone = Zone("Zone_TagValveB", _tagB, _tagBGrab, _rig);
            RestOn(_tagB, Quaternion.AngleAxis(90f, _right) * _rig.rotation, _deskPos + _right * 0.2f + _fwd * 0.08f, _deskPos.y + 0.9f);

            // Drip tray: goes on the floor in front of the plinth, under the vent cock; starts on the floor by the desk.
            _tray = Block("DripTray", _rig, Vector3.zero, new Vector3(0.24f, 0.03f, 0.18f), _steel);
            GameObjectUtility.SetStaticEditorFlags(_tray, 0);
            Vector3 vent = _airCock.transform.position;
            Vector3 underVent = P(0f, 0f, -0.25f - 0.12f);
            underVent += _right * Vector3.Dot(vent - underVent, _right);
            _tray.transform.SetPositionAndRotation(new Vector3(underVent.x, _floorY + 0.016f, underVent.z), _rig.rotation);
            _trayGrab = Grabbable(_tray, "Drip tray", false);
            _trayGrab.floorCollision = false; // it belongs on the floor, so touching it must not respawn the tray
            _trayZone = Zone("Zone_DripTray", _tray, _trayGrab, _rig);
            RestOn(_tray, _rig.rotation, _deskPos + _right * 0.6f, _floorY);

            // Log clipboard: hangs on a hook on the control post, page toward the player; starts flat on the desk.
            var clipBox = _clipboard.AddComponent<BoxCollider>();
            Vector3 deskPosition = _clipboard.transform.position;
            Quaternion deskRotation = _clipboard.transform.rotation;
            Align(_clipboard, Vector3.forward, -_fwd, Vector3.up, _up);
            FitBox(_clipboard, clipBox);
            Vector3 hook = _postBase + _up * 0.9f - _fwd * 0.055f;
            _clipboard.transform.position += hook - _clipboard.transform.TransformPoint(clipBox.center);
            _clipGrab = Grabbable(_clipboard, "Log clipboard", false);
            _clipZone = Zone("Zone_Clipboard", _clipboard, _clipGrab, _rig);
            _clipboard.transform.SetPositionAndRotation(deskPosition, deskRotation);
            var hookPeg = Block("ClipboardHook", _rig, hook + _up * 0.17f - _fwd * 0.01f, new Vector3(0.03f, 0.03f, 0.05f), _steel);
            Object.DestroyImmediate(hookPeg.GetComponent<Collider>());

            BuildLog.Write($"gauge on tap {assembled}, starts on pipe {_gaugeDKit.transform.position}; tray zone {_trayZone.transform.position}; clipboard hook {hook}");
        }

        /// <summary>Puts a model under a new root at its bounds center whose rotation is the station's yaw, and returns the root.</summary>
        private GameObject Wrap(GameObject model, string name)
        {
            Bounds b = WorldBounds(model);
            var root = new GameObject(name);
            root.transform.SetParent(model.transform.parent, false);
            root.transform.SetPositionAndRotation(b.center, _rig.rotation);
            model.name = name + "_Model";
            model.transform.SetParent(root.transform, true);
            var box = root.AddComponent<BoxCollider>();
            FitBox(root, box);
            return root;
        }

        private static GrabbableObject Grabbable(GameObject go, string label, bool kinematic)
        {
            var rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.3f;
            rb.isKinematic = kinematic;
            var grab = go.AddComponent<GrabbableObject>();
            grab.objectName = label;
            grab.canGrab = true;
            grab.canEquip = true;
            grab.canSnap = true;
            grab.inSnapPosition = false;
            grab.rb = rb;
            EditorUtility.SetDirty(grab);
            return grab;
        }

        /// <summary>Turns a part to rotation and sets its lowest point on height, centered over point.</summary>
        private static void RestOn(GameObject go, Quaternion rotation, Vector3 point, float height)
        {
            go.transform.rotation = rotation;
            Bounds b = WorldBounds(go);
            go.transform.position += new Vector3(point.x - b.center.x, height + 0.001f - b.min.y, point.z - b.center.z);
        }

        private static Bounds WorldBounds(GameObject go)
        {
            // Text labels are left out: their mesh bounds are the text box, not the part.
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>().Where(r => r.GetComponentInParent<TMP_Text>() == null).ToArray();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Sizes a box collider (in the object's local space) around all its renderers.</summary>
        private static void FitBox(GameObject go, BoxCollider box)
        {
            Bounds local = new Bounds();
            bool first = true;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                if (r.GetComponentInParent<TMP_Text>() != null) continue;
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
            box.size = local.size;
        }

        /// <summary>A snap zone at the part's current pose (its fitted pose); the trigger box is the part's box there, a little larger.</summary>
        private SnapZoneNew Zone(string name, GameObject part, GrabbableObject grab, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(part.transform.position, part.transform.rotation);
            var point = new GameObject("SnapPoint").transform;
            point.SetParent(go.transform, false);

            var partBox = part.GetComponent<BoxCollider>();
            Vector3 scale = part.transform.lossyScale;
            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = Vector3.Scale(partBox.center, scale);
            trigger.size = Vector3.Max(Vector3.Scale(partBox.size, scale) * 1.3f, Vector3.one * 0.06f);

            var zone = go.AddComponent<SnapZoneNew>();
            zone.snappableGrabbables = new List<GrabbableObject> { grab };
            zone.snapPoint = point;
            zone.SnapMaterial = _snapMaterial;
            zone.SnapZoneActive = false; // its step turns it on
            Set(zone, "onSnapParticlePrefab", _snapParticles);
            Set(zone, "onSnapAudioClip", _snapAudio);
            // Without the particle prefab the zone never sets up its audio either, so both go off together.
            Set(zone, "spawnParticlesOnSnap", _snapParticles != null);
            Set(zone, "playAudioEffectOnSnap", _snapParticles != null && _snapAudio != null);
            EditorUtility.SetDirty(zone);
            return zone;
        }

        private ValveHandwheel Valve(GameObject valve, float secondsClosedToOpen)
        {
            Transform wheel = Child(valve, "GateValve_Handwheel");
            var handwheel = valve.AddComponent<ValveHandwheel>();
            Set(handwheel, "wheel", wheel);
            Set(handwheel, "localAxis", BLocalDir(valve, wheel, Vector3.forward)); // the stem is Blender Z
            Set(handwheel, "secondsClosedToOpen", secondsClosedToOpen);
            var box = wheel.gameObject.AddComponent<BoxCollider>();
            box.size *= 1.25f;
            return handwheel;
        }

        private GaugeNeedle Needle(GameObject gauge)
        {
            Transform needle = Child(gauge, "PressureGauge_Needle");
            var gn = needle.gameObject.AddComponent<GaugeNeedle>();
            // The dial faces Blender -Y. Seen from the front, a positive Unity turn about the out-of-dial axis is clockwise.
            Set(gn, "localAxis", BLocalDir(gauge, needle, Vector3.down));
            Set(gn, "degreesPerUnit", 2.7f);
            return gn;
        }

        // ---------------------------------------------------------- steps

        private void BuildSteps()
        {
            Transform wheelA = Child(_valveA, "GateValve_Handwheel");
            Transform wheelB = Child(_valveB, "GateValve_Handwheel");
            Transform startBtn = Child(_station, "StartStopStation_Button_Start");
            Transform stopBtn = Child(_station, "StartStopStation_Button_Stop");

            // 01 walk up: trigger zone in front of the station.
            var s01 = Step<TriggerEnterStep>("01_WalkToPumpStation", "Go to the Pump Station",
                "Use WASD to walk toward the pump. Move the mouse to look around.", _pump.transform, 1.75f);
            Transform anchor01 = s01.UIAnchorPos;
            Vector3 anchor01Pos = anchor01.position;
            s01.transform.SetPositionAndRotation(P(0f, 1.2f, -1.4f), _rig.rotation);
            anchor01.position = anchor01Pos;
            var zone = s01.gameObject.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.size = new Vector3(4.5f, 2.4f, 1.2f);
            if (_playerCollider != null)
                SetList(s01, "collidersToPutInTrigger", new Object[] { _playerCollider });
            else
                Debug.LogWarning("Pump Station: no player collider found; set 01_WalkToPumpStation's collider list by hand.");

            var s02 = Step<CompleteOnFunctionStep>("02_InspectSuctionGauge", "Inspect the Suction Gauge",
                "Click the suction pressure gauge to check the reading.", _gaugeS.transform, 0.35f);
            var s03 = PoiStep("03_FitDischargeGauge", "Fit the Discharge Gauge",
                "Drag the loose gauge from the left side of the pipe to the empty tap. Hold Q or E until the stem points down, then release. You can also click once to pick it up and again to place it.",
                _gaugeDKit, _gaugeDGrab, _gaugeDZone);
            var s04 = Step<SnapObjectToZoneStep>("04_TagDischargeValve", "Tag the Discharge Valve",
                "Take the yellow VALVE B tag from the desk. Hang it above the discharge valve.", _tagB.transform, 0.3f);
            var s05 = Step<CompleteOnFunctionStep>("05_OpenSuctionValve", "Open the Suction Valve",
                "Open the suction valve (valve A) fully. Click its handwheel.", wheelA, 0.4f);
            var s06 = Step<CompleteOnFunctionStep>("06_CheckDischargeValve", "Check the Discharge Valve",
                "Check that the discharge valve (valve B) is closed. Click its handwheel to check.", wheelB, 0.4f);
            var s07 = Step<SnapObjectToZoneStep>("07_PlaceDripTray", "Place the Drip Tray",
                "Find the tray on the floor beside the desk. Place it in front of the pump, below the vent.", _tray.transform, 0.5f);
            var s08 = Step<CompleteOnFunctionStep>("08_PrimePump", "Prime the Pump",
                "Prime the pump: click the vent cock on top of the pump to open it until water shows, then it closes.", _airCock.transform, 0.35f);
            var s09 = Step<CompleteOnFunctionStep>("09_StartPump", "Start the Pump",
                "Press the green START button.", startBtn, 0.35f);
            var s10 = Step<CompleteOnFunctionStep>("10_OpenDischargeValve", "Open the Discharge Valve",
                "Slowly open the discharge valve (valve B) halfway. Click its handwheel.", wheelB, 0.4f);
            var s11 = Step<CompleteOnFunctionStep>("11_ReadDischargeGauge", "Read the Discharge Gauge",
                "Click the discharge pressure gauge to read it.", _gaugeDKit.transform, 0.35f);
            var s12 = Step<SnapObjectToZoneStep>("12_HangClipboard", "Bring the Log Clipboard",
                "Pick up the log clipboard from the desk and hang it on the hook on the control post.", _clipboard.transform, 0.4f);
            var s13 = Step<CompleteOnFunctionStep>("13_RecordReading", "Record the Reading",
                "Click the log clipboard to record the reading.", _clipboard.transform, 0.4f);
            var s14 = Step<CompleteOnFunctionStep>("14_StopPump", "Stop the Pump",
                "Press the red STOP button.", stopBtn, 0.35f);
            var s15 = Step<CompleteOnFunctionStep>("15_CloseDischargeValve", "Close the Discharge Valve",
                "Close the discharge valve (valve B). Click its handwheel.", wheelB, 0.4f);
            var s16 = Step<CompleteOnFunctionStep>("16_CloseSuctionValve", "Close the Suction Valve",
                "Close the suction valve (valve A). Click its handwheel.", wheelA, 0.4f);

            SequenceStep[] all = { s01, s02, s03, s04, s05, s06, s07, s08, s09, s10, s11, s12, s13, s14, s15, s16 };
            // The trigger step completes on the click itself so the surprise starts right away.
            foreach (SequenceStep s in all)
                SetEnum(s, "completeType", (int)SequenceStep.CompleteType.Instant);

            // Grab and snap.
            SnapStep(s04, _tagB, _tagBGrab, _tagBZone);
            SnapStep(s07, _tray, _trayGrab, _trayZone);
            SnapStep(s12, _clipboard, _clipGrab, _clipZone);

            // Clicks. A valve's onMoveFinished completes every step that moves it; CompleteStep ignores steps that aren't running.
            Bind(_gaugeS, s02, s02.CompleteStep);
            Bind(wheelA.gameObject, s05, _valveAWheel.OpenFully);
            UnityEventTools.AddPersistentListener(_valveAWheel.onMoveFinished, s05.CompleteStep);
            Bind(wheelB.gameObject, s06, s06.CompleteStep);
            Bind(_airCock, s08, _vent.Prime);
            UnityEventTools.AddPersistentListener(_vent.onPrimed, s08.CompleteStep);
            Bind(startBtn.gameObject, s09, startBtn.GetComponent<PushButtonPress>().Press, _controller.StartPump, s09.CompleteStep);
            Bind(wheelB.gameObject, s10, _valveBWheel.OpenHalf);
            UnityEventTools.AddPersistentListener(_valveBWheel.onMoveFinished, s10.CompleteStep);
            Bind(_gaugeDKit, s11, s11.CompleteStep);
            Bind(_clipboard, s13, _log.RecordReading, s13.CompleteStep);
            Bind(stopBtn.gameObject, s14, stopBtn.GetComponent<PushButtonPress>().Press, _controller.StopPump, s14.CompleteStep);
            Bind(wheelB.gameObject, s15, _valveBWheel.Close);
            UnityEventTools.AddPersistentListener(_valveBWheel.onMoveFinished, s15.CompleteStep);
            Bind(wheelA.gameObject, s16, _valveAWheel.Close);
            UnityEventTools.AddPersistentListener(_valveAWheel.onMoveFinished, s16.CompleteStep);
            EditorUtility.SetDirty(_valveAWheel);
            EditorUtility.SetDirty(_valveBWheel);
            EditorUtility.SetDirty(_vent);

            ConfigurePoi(_gaugeDKit, _gaugeDPoiGrab);

            // Sequence list on the scene's SceneSequenceManager.
            var sequence = Object.FindAnyObjectByType<SceneSequenceManager>(FindObjectsInactive.Include);
            if (sequence == null)
            {
                Debug.LogError("Pump Station: no SceneSequenceManager in the scene.");
                return;
            }
            SetList(sequence, "steps", all);
            SetList(sequence, "devStepsAutoComplete", new Object[0]);

            if (_anchorTemplate != null) Object.DestroyImmediate(_anchorTemplate);
        }

        private static void SnapStep(SequenceStep step, GameObject part, GrabbableObject grab, SnapZoneNew zone)
        {
            Set(step, "objectToSnap", part);
            Set(step, "zoneToSnapTo", zone);
            Set(step, "keepZoneActiveAfterStep", false);
            Set(step, "disableCanGrabOnSnap", true);
            Set(step, "disableCanEquipOnSnap", true);
            step.SequenceGrabbableObjects = new List<GrabbableObject> { grab };
            EditorUtility.SetDirty(step);
        }

        /// <summary>
        /// A POI close-up step: the view moves in front of the part's start and its zone, and the player drags the part
        /// across the view plane, turns it with Q/E and drops it on the zone. PoiAlignedSnap only opens the zone while the
        /// part is turned the right way, and ends the close-up when it snaps.
        /// </summary>
        private PlanarInteractionStep PoiStep(string name, string title, string instruction, GameObject part, GrabbableObject grab, SnapZoneNew zone)
        {
            Vector3 middle = Vector3.Lerp(part.transform.position, zone.transform.position, 0.5f);
            var step = Step<PlanarInteractionStep>(name, title, instruction, part.transform, 0.35f);
            step.UIAnchorPos.SetPositionAndRotation(middle + _up * 0.4f - _fwd * 0.15f, _rig.rotation); // in sight from the close-up camera

            var view = new GameObject("POIView").transform;
            view.SetParent(step.transform, false);
            Vector3 from = middle - _fwd * 1.14f + _up * 0.06f;
            view.SetPositionAndRotation(from, Quaternion.LookRotation(middle - from, _up));

            Set(step, "objectInteractor", _poi);
            SetEnum(step, "endPoiType", (int)PlanarInteractionStep.EndPOIType.NoEnd);       // PoiAlignedSnap ends it on the snap
            SetEnum(step, "interactorType", (int)PlanarInteractionStep.InteractorType.Custom);
            SetEnum(step, "stepActivePlane", (int)PlanarInteractionStep.ActivePlane.Front);
            Set(step, "beginPOI", true);
            Set(step, "poiCameraSnapPosition", view);
            Set(step, "openCapAutomatically", false);
            step.SequenceGrabbableObjects = new List<GrabbableObject> { grab };
            step.RestrictedKinematicOnStart = true; // with restrictive grabbing on, don't let the part drop off its rest spot

            var fit = step.gameObject.AddComponent<PoiAlignedSnap>();
            Set(fit, "step", step);
            Set(fit, "zone", zone);
            Set(fit, "part", grab);
            Set(fit, "poiRoot", _poi.transform);
            SetList(fit, "poiPlanes", new Object[] { _poiPlane, _poiBackPlane }.Where(t => t != null).ToArray());
            Set(fit, "partLocalUp", Vector3.up); // the part's root is turned only about the vertical, so its own up is world up when fitted
            UnityEventTools.AddPersistentListener(step.StepStartEvent, fit.Arm);

            EditorUtility.SetDirty(step);
            return step;
        }

        /// <summary>Points the kept POI prefab at this lab's close-up part instead of MttAssay's.</summary>
        private void ConfigurePoi(GameObject part, Quaternion grabRotation)
        {
            var so = new SerializedObject(_poi);
            SerializedProperty list = so.FindProperty("PlanarObjects");
            list.arraySize = 1;
            SerializedProperty po = list.GetArrayElementAtIndex(0);
            po.FindPropertyRelative("AlignmentObject").objectReferenceValue = part;
            po.FindPropertyRelative("AlignmentPosition").vector3Value = part.transform.position;
            po.FindPropertyRelative("AlignmentRotation").vector3Value = part.transform.eulerAngles;
            po.FindPropertyRelative("AlignmentOffset").vector3Value = Vector3.zero;
            po.FindPropertyRelative("IsKinematic").boolValue = true; // stays put when the close-up resets it
            po.FindPropertyRelative("ManipulationType").enumValueIndex = (int)PlanarObject.ManipulateType.ManualRotation;
            po.FindPropertyRelative("defaultRotationEulers").vector3Value = grabRotation.eulerAngles;
            so.FindProperty("BackPlanarObjects").arraySize = 0;
            so.FindProperty("FillColliders").arraySize = 0;
            // The view plane faces the player: world XY when the station faces along Z, world ZY when it faces along X.
            so.FindProperty("planeAxis").enumValueIndex = Mathf.Abs(_fwd.x) > 0.5f
                ? (int)PlanarObjectInteractor.PlaneAxis.ZY : (int)PlanarObjectInteractor.PlaneAxis.XY;
            // Q/E turn the part about its own Z, which is the view direction for this part (its rotation is a pure yaw).
            so.FindProperty("rotationMode").enumValueIndex = (int)PlanarObjectInteractor.RotationMode.ZAxis;
            so.FindProperty("poiAreaDepth").floatValue = 0.1f;
            so.FindProperty("poiAreaWidth").floatValue = 1.5f;
            so.FindProperty("debugAutoStartPOI").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            BuildLog.Write($"POI plane axis {(Mathf.Abs(_fwd.x) > 0.5f ? "ZY" : "XY")}");
        }

        private T Step<T>(string name, string title, string instruction, Transform target, float anchorHeight) where T : SequenceStep
        {
            var go = new GameObject(name);
            go.transform.SetParent(_stepsRoot, false);
            go.transform.SetPositionAndRotation(target.position, _rig.rotation);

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
            // Panel sits above and a little to the player's side of the part it is about.
            anchor.transform.SetPositionAndRotation(target.position + _up * anchorHeight - _fwd * 0.15f, _rig.rotation);

            var step = go.AddComponent<T>();
            step.platformType = SequenceStep.PlatformType.Both;
            step.panelType = TextPanel.PanelType.Instruction;
            step.UIAnchorPos = anchor.transform;
            step.PanelScale = 0.7f;
            step.SequenceStepName = title;
            step.SequenceInstruction = instruction;
            step.SequenceCompleteText = "[COMPLETE_TEXT]";
            step.timeToWait = 0f;

            var so = new SerializedObject(step);
            so.FindProperty("arrowPointerData.displayPointer").boolValue = true;
            so.FindProperty("arrowPointerData.pointAtObject").objectReferenceValue = target.gameObject;
            so.FindProperty("arrowPointerData.offset").vector3Value = new Vector3(0f, 0.25f, 0f);
            so.FindProperty("arrowPointerData.bobScale").floatValue = 0.25f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return step;
        }

        private static void Bind(GameObject clickable, SequenceStep step, params UnityAction[] calls)
        {
            var target = clickable.GetComponent<StepClickTarget>();
            if (target == null) target = clickable.AddComponent<StepClickTarget>();
            var binding = new StepClickTarget.Binding { step = step };
            foreach (UnityAction call in calls)
                UnityEventTools.AddPersistentListener(binding.onClick, call);
            target.bindings.Add(binding);
            EditorUtility.SetDirty(target);
        }

        // ---------------------------------------------------------- serialized-field setters

        private static void Set(Object target, string field, object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null) throw new System.Exception($"Pump Station: {target.GetType().Name} has no field '{field}'.");
            switch (value)
            {
                case null: p.objectReferenceValue = null; break;
                case Object o: p.objectReferenceValue = o; break;
                case float f: p.floatValue = f; break;
                case int i: p.intValue = i; break;
                case bool b: p.boolValue = b; break;
                case Vector3 v: p.vector3Value = v; break;
                case string s: p.stringValue = s; break;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetEnum(Object target, string field, int index)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).enumValueIndex = index;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetList(Object target, string field, Object[] items)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            p.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++)
                p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
