using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the study's own scenes and registers them in Build Settings:
///  PracticeRoom: the standard lab room with a 6-step controls tutorial (walk, grab, snap, click, open a door). Never a surprise.
///  Assessment and End: a camera and an AssessmentController (questions come from Resources/StudyQuestions).
/// Also sets the three original labs' surprise targets in StudyConfig.
/// Menu: Tools > Study. Each scene is built in the background (opened additively, saved, closed), so the open scene is untouched.
/// </summary>
public static class StudySceneBuilder
{
    private const string SourceScene = "Assets/Scenes/MttAssay.unity";
    private const string StudyConfigPath = "Assets/Resources/StudyConfig.asset";

    private static readonly HashSet<string> KeepRoots = new()
    {
        "XR Interaction Setup (MP Variant)", "XRI Network Game Manager", "NetworkManager_VR_Mutliplayer_Template",
        "===== Managers =====", "Managers", "===== Lighting ========", "Directional Light",
        "===== Garden Lighting =====", "=== Sequence Objects ====", "====== Steps =======",
        "EventSystem", "Cinemachine", "LoadingScreen", "Floating Display", "GrabbedShadow", "Confetti_PS",
        "PC_Player", "LabRoom", "LabRoom 1",
    };

    [MenuItem("Tools/Study/Build All Study Scenes")]
    public static void BuildAll()
    {
        BuildPractice();
        BuildScreens();
        SetUpOriginalLabs();
    }

    [MenuItem("Tools/Study/Smoke Test/Original Labs and Study Rooms")]
    public static void SmokeTestOriginals() => LabSmokeTest.Start("Extraction", "HplcLab", "MttAssay", "PracticeRoom");

    [MenuItem("Tools/Study/Build Practice Room")]
    public static void BuildPractice() => BuildFromLabRoom("Assets/Scenes/PracticeRoom.unity", b => b.Practice());

    [MenuItem("Tools/Study/Build Assessment and End Scenes")]
    public static void BuildScreens()
    {
        foreach (string path in new[] { "Assets/Scenes/Assessment.unity", "Assets/Scenes/End.unity" })
        {
            Scene active = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var cam = new GameObject("Main Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.13f, 0.15f, 0.18f);
            new GameObject("Assessment").AddComponent<AssessmentController>();
            EditorSceneManager.SaveScene(scene, path);
            SceneManager.SetActiveScene(active);
            EditorSceneManager.CloseScene(scene, true);
            Register(path);
        }
        Debug.Log("Study: built Assessment and End scenes.");
    }

    /// <summary>Surprise targets and motions for Extraction, HPLC and MTT (the old HPLC target name didn't exist).</summary>
    [MenuItem("Tools/Study/Set Up Original Lab Surprises")]
    public static void SetUpOriginalLabs()
    {
        var config = AssetDatabase.LoadAssetAtPath<StudyConfig>(StudyConfigPath);
        if (config == null) { Debug.LogError("Study: no StudyConfig at " + StudyConfigPath); return; }

        void Set(string scene, string display, string trigger, string targets, SurpriseAnimation.Motion motion)
        {
            StudyLab lab = config.Find(scene);
            if (lab == null) { lab = new StudyLab { sceneName = scene }; config.labs.Add(lab); }
            lab.displayName = display;
            lab.triggerStepName = trigger;
            lab.surpriseTargetName = targets;
            lab.surpriseMotion = motion;
        }

        Set("Extraction", "Plant Extraction", "22_TurnOnRotoVac [FunctionStep]", "RotoVac, SampleFlask250mL", SurpriseAnimation.Motion.Wobble);
        Set("HplcLab", "HPLC", "16_ActivatePump", "Solvent Bottle Water, Solvent Bottle Methanol", SurpriseAnimation.Motion.Hop);
        Set("MttAssay", "MTT Assay", "19_Run_Vortex", "Vortex, ConicalTube", SurpriseAnimation.Motion.Slide);
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
        Debug.Log("Study: original lab surprises set in StudyConfig.");
    }

    // ------------------------------------------------------------------ shared scene setup

    private static void BuildFromLabRoom(string path, System.Action<RoomBuilder> build)
    {
        AssetDatabase.DeleteAsset(path);
        if (!AssetDatabase.CopyAsset(SourceScene, path)) { Debug.LogError("Study: could not copy " + SourceScene); return; }

        Scene active = SceneManager.GetActiveScene();
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            Lightmapping.lightingDataAsset = null; // MttAssay's bake would show furniture that is gone
            build(new RoomBuilder(scene));
            BakePrep.PrepareScene(scene, line => Debug.Log("Study bake prep:" + line));
            EditorSceneManager.SaveScene(scene);
            Register(path);
            Debug.Log("Study: built " + path);
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
        }
        finally
        {
            if (active.IsValid()) SceneManager.SetActiveScene(active);
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void Register(string path)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == path)) return;
        scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private class RoomBuilder
    {
        private readonly Scene _scene;
        private Transform _steps, _room, _rig, _player;
        private Collider _playerCollider;
        private GameObject _anchorTemplate;
        private Material _snapMaterial;
        private GameObject _snapParticles;
        private AudioClip _snapAudio;
        private float _floorY;
        private Bounds _floor;

        public RoomBuilder(Scene scene)
        {
            _scene = scene;
            Clean();
            PlaceStation();
        }

        private IEnumerable<T> InScene<T>() where T : Component =>
            Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c.gameObject.scene == _scene);

        private void Clean()
        {
            SnapZoneNew template = InScene<SnapZoneNew>().FirstOrDefault();
            if (template != null)
            {
                var so = new SerializedObject(template);
                _snapMaterial = so.FindProperty("SnapMaterial").objectReferenceValue as Material;
                _snapParticles = so.FindProperty("onSnapParticlePrefab").objectReferenceValue as GameObject;
                _snapAudio = so.FindProperty("onSnapAudioClip").objectReferenceValue as AudioClip;
            }

            foreach (GameObject root in _scene.GetRootGameObjects())
                if (!KeepRoots.Contains(root.name) && !StandardLabRoom.IsFurniture(root.name))
                    Object.DestroyImmediate(root);
            _room = StandardLabRoom.Keep(_scene, Debug.Log);

            _steps = _scene.GetRootGameObjects().First(r => r.name == "====== Steps =======").transform;
            UIAnchorPoint anchor = _steps.GetComponentsInChildren<UIAnchorPoint>(true).FirstOrDefault();
            if (anchor != null)
            {
                _anchorTemplate = Object.Instantiate(anchor.gameObject);
                _anchorTemplate.SetActive(false);
            }
            for (int i = _steps.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(_steps.GetChild(i).gameObject);

            PlayerController player = InScene<PlayerController>().FirstOrDefault();
            if (player != null)
            {
                GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(player.gameObject);
                _player = root != null ? root.transform : player.transform.root;
                _playerCollider = _player.GetComponentInChildren<CharacterController>(true);
            }
        }

        /// <summary>A station in the middle of the room's floor, with the player 2.4 m back facing it.</summary>
        private void PlaceStation()
        {
            Vector3 playerPos = _player != null ? _player.position : Vector3.zero;
            _floor = new Bounds(playerPos, new Vector3(8f, 0f, 8f));
            float best = float.MaxValue;
            foreach (Renderer r in InScene<Renderer>().Where(r => r.name == "Floor"))
            {
                Vector3 c = r.bounds.ClosestPoint(new Vector3(playerPos.x, r.bounds.center.y, playerPos.z));
                float d = Vector2.Distance(new Vector2(c.x, c.z), new Vector2(playerPos.x, playerPos.z));
                if (d < best) { best = d; _floor = r.bounds; }
            }
            _floorY = _floor.max.y;

            Vector3 center = new(_floor.center.x, _floorY, _floor.center.z);
            Vector3 fwd = center - new Vector3(playerPos.x, _floorY, playerPos.z);
            fwd = fwd.sqrMagnitude < 0.25f ? Vector3.forward
                : Mathf.Abs(fwd.x) > Mathf.Abs(fwd.z) ? new Vector3(Mathf.Sign(fwd.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(fwd.z));

            _rig = new GameObject("StudyStation").transform;
            _rig.SetPositionAndRotation(center, Quaternion.LookRotation(fwd));
            if (_player != null)
            {
                Vector3 spawn = center - fwd * 2.4f;
                _player.SetPositionAndRotation(new Vector3(spawn.x, playerPos.y, spawn.z), Quaternion.LookRotation(fwd));
            }
        }

        private Vector3 P(float x, float y, float z) => _rig.TransformPoint(new Vector3(x, y, z));

        // ---------------------------------------------------------- the two rooms

        public void Practice()
        {
            Material grey = Mat("M_Study_Bench", new Color(0.36f, 0.37f, 0.4f));
            Block("Bench", _rig, P(0f, 0.45f, 0f), new Vector3(1.6f, 0.9f, 0.7f), grey);

            GameObject beaker = Prim(PrimitiveType.Cylinder, "PracticeBeaker", P(-0.5f, 0.96f, 0f), new Vector3(0.08f, 0.06f, 0.08f), Mat("M_Study_Glass", new Color(0.7f, 0.85f, 1f)));
            Object.DestroyImmediate(beaker.GetComponent<Collider>());
            beaker.AddComponent<BoxCollider>();
            var rb = beaker.AddComponent<Rigidbody>();
            rb.mass = 0.2f;
            var grab = beaker.AddComponent<GrabbableObject>();
            grab.objectName = "Beaker";
            grab.canGrab = grab.canEquip = grab.canSnap = true;
            grab.rb = rb;

            Block("Tray", _rig, P(0f, 0.905f, 0f), new Vector3(0.3f, 0.01f, 0.22f), Mat("M_Study_Tray", new Color(0.2f, 0.45f, 0.75f)));
            SnapZoneNew zone = Zone("TraySnapZone", beaker, grab, P(0f, 0.97f, 0f));

            GameObject buttonBase = Block("ButtonBox", _rig, P(0.45f, 0.95f, 0.05f), new Vector3(0.14f, 0.1f, 0.14f), grey);
            GameObject button = Prim(PrimitiveType.Cylinder, "StartButton", P(0.45f, 1.01f, 0.05f), new Vector3(0.08f, 0.015f, 0.08f), Mat("M_Study_Red", new Color(0.85f, 0.15f, 0.12f)));
            button.transform.SetParent(buttonBase.transform.parent, true);

            // A small cabinet at the right end of the bench with a door that swings open.
            GameObject cabinet = Block("Cabinet", _rig, P(0.65f, 1.1f, 0.15f), new Vector3(0.28f, 0.4f, 0.28f), Mat("M_Study_Cabinet", new Color(0.85f, 0.8f, 0.7f)));
            var hinge = new GameObject("DoorHinge").transform;
            // A root object with no rotation: DoorController turns the hinge's local Y to 0 and 90 degrees.
            hinge.position = P(0.51f, 1.1f, 0.15f - 0.145f);
            hinge.rotation = Quaternion.identity;
            GameObject door = Block("CabinetDoor", hinge, P(0.65f, 1.1f, 0.15f - 0.145f), new Vector3(0.28f, 0.4f, 0.02f), Mat("M_Study_Door", new Color(0.55f, 0.42f, 0.3f)));
            var doors = cabinet.AddComponent<DoorController>();
            doors.leftHinge = hinge;

            var s1 = Step<TriggerEnterStep>("01_WalkToBench", "Walk", "Use W A S D to walk up to the bench. Move the mouse to look around.", _rig.gameObject);
            var walk = s1.gameObject.AddComponent<BoxCollider>();
            walk.isTrigger = true;
            walk.center = Vector3.zero;
            walk.size = new Vector3(2f, 2f, 0.9f);
            s1.transform.position = P(0f, 1f, -0.95f);
            if (_playerCollider != null) SetList(s1, "collidersToPutInTrigger", new Object[] { _playerCollider });

            var s2 = Step<GrabObjectStep>("02_GrabBeaker", "Pick Up", "Look at the beaker and click to pick it up.", beaker);
            Set(s2, "_objectToGrab", beaker);
            Set(s2, "allowEquip", true);
            s2.SequenceGrabbableObjects = new List<GrabbableObject> { grab };

            var s3 = Step<SnapObjectToZoneStep>("03_PlaceBeaker", "Place", "Carry the beaker to the blue tray and drop it onto the glowing spot.", zone.gameObject);
            Set(s3, "objectToSnap", beaker);
            Set(s3, "zoneToSnapTo", zone);
            Set(s3, "keepZoneActiveAfterStep", false);
            Set(s3, "disableCanGrabOnSnap", true);
            Set(s3, "disableCanEquipOnSnap", true);
            s3.SequenceGrabbableObjects = new List<GrabbableObject> { grab };

            var s4 = Step<CompleteOnFunctionStep>("04_PressButton", "Press a Button", "Click the red button to start the machine.", button);
            Bind(button, s4, s4.CompleteStep);

            var s5 = Step<CompleteOnFunctionStep>("05_OpenCabinet", "Open a Door", "Click the cabinet door to open it.", door);
            Bind(door, s5, doors.ToggleDoor, s5.CompleteStep);

            var s6 = Step<WaitAndAutoCompleteStep>("06_PracticeDone", "Practice Done", "That's all the controls you need. The labs start next.", _rig.gameObject);
            Set(s6, "timeToAutoComplete", 3f);

            Finish(new SequenceStep[] { s1, s2, s3, s4, s5, s6 });
            StandardLabRoom.ClearAround(_room, _rig, _player, 1.2f, Debug.Log);
        }

        // ---------------------------------------------------------- helpers

        private void Finish(SequenceStep[] steps)
        {
            foreach (SequenceStep s in steps)
                SetEnum(s, "completeType", (int)SequenceStep.CompleteType.Instant);
            SceneSequenceManager sequence = InScene<SceneSequenceManager>().First();
            SetList(sequence, "steps", steps);
            SetList(sequence, "devStepsAutoComplete", new Object[0]);
            if (_anchorTemplate != null) Object.DestroyImmediate(_anchorTemplate);
        }

        private T Step<T>(string name, string title, string instruction, GameObject target) where T : SequenceStep
        {
            var go = new GameObject(name);
            go.transform.SetParent(_steps, false);
            go.transform.SetPositionAndRotation(target.transform.position, _rig.rotation);
            GameObject anchor = _anchorTemplate != null ? Object.Instantiate(_anchorTemplate, go.transform) : new GameObject();
            anchor.name = "UIAnchorPoint";
            anchor.SetActive(true);
            anchor.transform.SetParent(go.transform, false);
            anchor.transform.SetSiblingIndex(0);
            anchor.transform.SetPositionAndRotation(P(-0.55f, 1.45f, 0.3f), _rig.rotation);

            var step = go.AddComponent<T>();
            step.platformType = SequenceStep.PlatformType.Both;
            step.panelType = TextPanel.PanelType.Instruction;
            step.UIAnchorPos = anchor.transform;
            step.PanelScale = 0.6f;
            step.SequenceStepName = title;
            step.SequenceInstruction = instruction;
            step.SequenceCompleteText = instruction;
            step.timeToWait = 0f;
            return step;
        }

        private SnapZoneNew Zone(string name, GameObject part, GrabbableObject grab, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_rig, false);
            go.transform.SetPositionAndRotation(at, part.transform.rotation);
            var point = new GameObject("SnapPoint").transform;
            point.SetParent(go.transform, false);
            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(0.2f, 0.2f, 0.2f);
            var zone = go.AddComponent<SnapZoneNew>();
            zone.snappableGrabbables = new List<GrabbableObject> { grab };
            zone.snapPoint = point;
            zone.SnapMaterial = _snapMaterial;
            zone.SnapZoneActive = false;
            Set(zone, "onSnapParticlePrefab", _snapParticles);
            Set(zone, "onSnapAudioClip", _snapAudio);
            Set(zone, "spawnParticlesOnSnap", _snapParticles != null);
            Set(zone, "playAudioEffectOnSnap", _snapParticles != null && _snapAudio != null);
            return zone;
        }

        private static Material Mat(string name, Color color)
        {
            string path = $"Assets/Materials/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private GameObject Prim(PrimitiveType type, string name, Vector3 at, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(_rig, false);
            go.transform.SetPositionAndRotation(at, _rig.rotation);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private GameObject Block(string name, Transform parent, Vector3 at, Vector3 scale, Material mat)
        {
            GameObject go = Prim(PrimitiveType.Cube, name, at, scale, mat);
            go.transform.SetParent(parent, true);
            return go;
        }

        private static void Bind(GameObject clickable, SequenceStep step, params UnityAction[] calls)
        {
            var target = clickable.GetComponent<StepClickTarget>();
            if (target == null) target = clickable.AddComponent<StepClickTarget>();
            var binding = new StepClickTarget.Binding { step = step };
            foreach (UnityAction call in calls)
                UnityEventTools.AddPersistentListener(binding.onClick, call);
            target.bindings.Add(binding);
        }

        private static void Set(Object target, string field, object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field) ?? throw new System.Exception($"{target.GetType().Name} has no field '{field}'.");
            switch (value)
            {
                case null: p.objectReferenceValue = null; break;
                case Object o: p.objectReferenceValue = o; break;
                case float f: p.floatValue = f; break;
                case bool b: p.boolValue = b; break;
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
