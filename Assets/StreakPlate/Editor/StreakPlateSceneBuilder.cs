using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;
using K = LabSceneKit;

/// <summary>
/// Builds Assets/Scenes/StreakPlate.unity on LabSceneKit: one bench with the aseptic-technique kit (models from
/// Assets/Models/StreakPlate) and 16 steps. Trigger: 06_LightBurner (click the striker). Surprise: the fresh plate's
/// lid pops up, coin-flips and lands (Blender clip on SurpriseHop, attached with SurpriseRig).
/// Menu: Tools > Labs > Build Streak Plate. Rebuilds from MttAssay each time; never bakes lighting.
/// Only existing scripts are used: StepClickTarget, TriggerEnterStep (loop tip and towel in zones), PoiAlignedSnap,
/// PushButtonPress, PourAction (as a "move to a pose" for the lids), HingeController, SurpriseAnimation.
/// </summary>
public static class StreakPlateSceneBuilder
{
    private const string ModelDir = "Assets/Models/StreakPlate/";
    private const string Root = "Assets/StreakPlate";

    // Touch boxes (real size; the station is scaled 1.8x afterwards). Big enough to hit with a part held at arm's
    // length on PC: the first 4 cm flame box could not be found by a player (playtest 2026-12-13).
    private static readonly Vector3 FlameZone = Vector3.one * 0.12f;
    private static readonly Vector3 ColonyZone = Vector3.one * 0.06f;

    /// <summary>Applies the zone sizes above to the built scene without a rebuild.</summary>
    [MenuItem("Tools/Labs/Streak Plate: Resize Touch Zones")]
    public static void ResizeTouchZones()
    {
        var s = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/StreakPlate.unity");
        Transform steps = s.GetRootGameObjects().First(r => r.name == "====== Steps =======").transform;
        float scale = s.GetRootGameObjects().First(r => r.name == "StreakPlateLab").transform.localScale.y;
        foreach (Transform t in steps)
        {
            Vector3? size = t.name is "07_FlameLoop" or "13_FlameLoopAgain" ? FlameZone : t.name == "09_PickColony" ? ColonyZone : null;
            if (size == null || !t.TryGetComponent(out BoxCollider box)) continue;
            box.size = size.Value * scale;
            EditorUtility.SetDirty(box);
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(s);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(s);
    }

    [MenuItem("Tools/Labs/Build Streak Plate")]
    public static void Build()
    {
        K.Build(new K.Spec
        {
            sceneName = "StreakPlate",
            displayName = "Streak Plate",
            root = Root,
            modelDirs = new[] { ModelDir },
            triggerStepName = "06_LightBurner",
            surpriseTargetName = "PetriLid",
        }, BuildLab);
    }

    private static void BuildLab(K kit)
    {
        kit.RemapAtlas("StreakLab");
        kit.PlaceBench(1.6f, 0.8f);
        Quaternion kitRot = kit.KitRotation;
        Vector3 Blender(float x, float y, float z) => kitRot * K.B(new Vector3(x, y, z));
        Material glass = AssetDatabase.LoadAssetAtPath<Material>($"{Root}/Materials/StreakLabGlass.mat");
        Material flameMat = kit.MakeMaterial("M_Streak_Flame", new Color(0.35f, 0.55f, 1f, 0.45f), 0f, 0.2f, true,
            new Color(0.3f, 0.5f, 1.6f));
        Material hotMat = kit.MakeMaterial("M_Streak_HotWire", new Color(1f, 0.45f, 0.1f), 0f, 0.3f, false,
            new Color(2.2f, 0.7f, 0.1f));
        Material wetMat = kit.MakeMaterial("M_Streak_Wet", new Color(0.8f, 0.9f, 1f, 0.18f), 0f, 0.98f, true);

        // ---------------------------------------------------------------- props
        GameObject spray = kit.Prop("SprayBottle", "SprayBottle", kit.Bench(-0.62f, -0.20f), label: "70% ethanol");
        GameObject trigger = K.Child(spray, "SprayBottle_Trigger").gameObject;
        var sprayPress = trigger.AddComponent<PushButtonPress>();
        K.Set(sprayPress, "localPressDirection", trigger.transform.InverseTransformDirection(kit.Fwd));
        K.Set(sprayPress, "travel", 0.006f);
        GameObject wet = kit.Block("WetPatch", kit.Rig, kit.Bench(-0.15f, -0.02f, 0.0008f), new Vector3(0.7f, 0.001f, 0.35f),
            wetMat, collider: false);
        wet.SetActive(false);
        GameObject towel = kit.Part("PaperTowel", "PaperTowel", "paper towel", kit.Bench(-0.45f, -0.27f), out _);

        GameObject source = kit.Prop("SourcePlate", "SourcePlate", kit.Bench(-0.2f, 0f), collider: false, label: "Source plate");
        GameObject sourceLid = kit.Spawn("PetriLid", source.transform, "SourcePlateLid");
        sourceLid.transform.SetPositionAndRotation(LidSocket(source), kitRot);
        K.SetMaterial(sourceLid, "SurpriseHop", glass);

        // The fresh plate is fitted into the incubator in a close-up at the end, so it starts at the shelf's depth.
        GameObject fresh = kit.Part("FreshPlate", "FreshPlate", "fresh agar plate", kit.Bench(0.2f, 0f), out GrabbableObject freshGrab);
        GameObject[] streaks = new GameObject[4];
        for (int i = 0; i < 4; i++) (streaks[i] = K.Child(fresh, $"FreshPlate_Streak{i + 1}").gameObject).SetActive(false);
        GameObject label = K.Child(fresh, "FreshPlate_Label").gameObject;
        label.SetActive(false);

        var lid = new GameObject("PetriLid");   // surprise target
        lid.transform.SetParent(fresh.transform, false);
        lid.transform.SetPositionAndRotation(LidSocket(fresh), kitRot);
        var surprise = lid.AddComponent<SurpriseAnimation>();
        SurpriseRig.Attach(surprise, ModelDir + "PetriLid.fbx", lid.transform, new Transform[0]);
        K.SetMaterial(lid, "SurpriseHop", glass);

        PourAction openSource = LidMove(kit, sourceLid, kit.Bench(-0.2f, -0.17f), true);
        PourAction closeSource = LidMove(kit, sourceLid, sourceLid.transform.position, false);
        PourAction openFresh = LidMove(kit, lid, kit.Bench(0.2f, -0.17f), true);
        PourAction closeFresh = LidMove(kit, lid, lid.transform.position, false);

        GameObject burner = kit.Part("BunsenBurner", "BunsenBurner", "Bunsen burner", kit.Bench(-0.58f, 0.22f), out GrabbableObject burnerGrab);
        GameObject flame = K.Child(burner, "BunsenBurner_Flame").gameObject;
        K.SetMaterial(burner, "BunsenBurner_Flame", flameMat);
        flame.SetActive(false);
        SnapZoneNew burnerZone = kit.Zone("Zone_Burner", burner, burnerGrab, kit.Bench(0f, 0.14f));
        Vector3 flameAt = burnerZone.transform.position + Blender(0f, 0f, 0.20f);

        GameObject striker = kit.Prop("Striker", "Striker", kit.Bench(0.14f, 0.28f), label: "Striker");
        Transform arm = K.Child(striker, "Striker_Arm");
        var squeeze = arm.gameObject.AddComponent<PushButtonPress>();
        K.Set(squeeze, "localPressDirection", arm.InverseTransformDirection(-kit.Up));
        K.Set(squeeze, "travel", 0.008f);
        K.Set(squeeze, "seconds", 0.25f);

        GameObject loop = kit.Part("InoculatingLoop", "InoculatingLoop", "inoculating loop", kit.Bench(0f, -0.27f), out _);
        var tipGo = new GameObject("LoopTip");
        tipGo.transform.SetParent(loop.transform, false);
        tipGo.transform.position = K.Socket(loop, "Socket_Tip");
        var tip = tipGo.AddComponent<SphereCollider>();
        tip.isTrigger = true;
        tip.radius = 0.008f;
        Transform wire = K.Child(loop, "InoculatingLoop_Wire");
        var hot = new GameObject("WireHot");
        hot.transform.SetParent(wire, false);
        hot.transform.localScale = Vector3.one * 1.05f;
        hot.AddComponent<MeshFilter>().sharedMesh = wire.GetComponent<MeshFilter>().sharedMesh;
        hot.AddComponent<MeshRenderer>().sharedMaterial = hotMat;
        hot.SetActive(false);

        kit.Prop("Marker", "Marker", kit.Bench(0.36f, -0.26f), collider: false, label: "Marker");

        GameObject incubator = kit.Prop("Incubator", "Incubator", kit.Bench(0.58f, 0.03f), collider: false, label: "Incubator");
        Transform door = K.Child(incubator, "Incubator_Door");
        HingeController doorHinge = K.Hinge(incubator, door, door.InverseTransformDirection(kit.Up), 100f, 120f);
        // Upside down on the shelf (agar side up), as plates are incubated.
        SnapZoneNew shelfZone = kit.Zone("Zone_IncubatorShelf", fresh, freshGrab, K.Socket(incubator, "Socket_Shelf"),
            Quaternion.AngleAxis(180f, kit.Fwd) * kitRot);

        // ---------------------------------------------------------------- steps
        var s01 = kit.WalkStep("01_WalkToBench", "Go to the Lab Bench", "Walk up to the lab bench.", fresh);
        var s02 = kit.ClickStep("02_SprayBench", "Disinfect the Bench",
            "Click the spray bottle to spray the bench with 70% ethanol.", spray, sprayPress.Press);
        K.SetActive(K.Click(spray, s02), wet, true);
        var s03 = Touch(kit, "03_WipeBench", "Wipe the Bench", "Pick up the paper towel and wipe the wet bench.",
            towel, towel.GetComponent<BoxCollider>(), wet.transform.position + kit.Up * 0.08f, new Vector3(0.7f, 0.2f, 0.35f));
        K.SetActive(s03.StepCompleteEvent, wet, false);
        var s04 = kit.ClickStep("04_LabelPlate", "Label the Plate",
            "Click the fresh plate to write the organism and date on its bottom edge.", fresh);
        K.SetActive(K.Click(fresh, s04), label, true);
        var s05 = kit.SnapStep("05_SetUpBurner", "Set Up the Burner",
            "Put the Bunsen burner in the middle of the bench, behind the plates.", burner, burnerGrab, burnerZone);
        var s06 = kit.ClickStep("06_LightBurner", "Light the Burner",
            "Click the striker to light the Bunsen burner.", striker, squeeze.Press);
        K.SetActive(K.Click(striker, s06), flame, true);
        var s07 = Touch(kit, "07_FlameLoop", "Flame the Loop",
            "Pick up the loop and hold its wire in the flame until it glows red.", burner, tip, flameAt, FlameZone);
        K.SetActive(s07.StepCompleteEvent, hot, true);
        var s08 = kit.ClickStep("08_OpenSourcePlate", "Open the Source Plate",
            "Click the lid of the source plate to lift it.", sourceLid, openSource.Pour);
        K.SetActive(s08.StepCompleteEvent, hot, false);   // the loop has cooled
        var s09 = Touch(kit, "09_PickColony", "Pick a Colony",
            "Touch the loop to one colony on the source plate.", source, tip, K.Socket(source, "Socket_Colony"), ColonyZone);
        var s10 = kit.ClickStep("10_CloseSourcePlate", "Close the Source Plate",
            "Click the lid to put it back on the source plate.", sourceLid, closeSource.Pour);
        var s11 = kit.ClickStep("11_OpenFreshPlate", "Open the Fresh Plate",
            "Click the lid of the fresh plate to lift it.", lid, openFresh.Pour);
        var s12 = Touch(kit, "12_StreakQuadrant1", "Streak Quadrant 1",
            "Drag the loop across the top-left quarter of the fresh plate.", fresh, tip, K.Socket(fresh, "Socket_Q1"),
            new Vector3(0.035f, 0.02f, 0.035f));
        K.SetActive(s12.StepCompleteEvent, streaks[0], true);
        var s13 = Touch(kit, "13_FlameLoopAgain", "Flame the Loop Again",
            "Hold the loop in the flame again until it glows.", burner, tip, flameAt, FlameZone);
        K.SetActive(s13.StepCompleteEvent, hot, true);
        var s14 = Touch(kit, "14_StreakQuadrants2to4", "Streak Quadrants 2 to 4",
            "Drag the loop from the end of quadrant 1 through quadrants 2, 3 and 4, going round clockwise.", fresh, tip,
            K.Socket(fresh, "Socket_Q3"), new Vector3(0.035f, 0.02f, 0.035f));
        K.SetActive(s14.StepStartEvent, hot, false);
        for (int i = 1; i < 4; i++) K.SetActive(s14.StepCompleteEvent, streaks[i], true);
        var s15 = kit.ClickStep("15_CloseFreshPlate", "Close the Fresh Plate",
            "Click the lid to put it back on the fresh plate.", lid, closeFresh.Pour);
        var s16 = kit.PoiStep("16_IncubatePlate", "Incubate the Plate",
            "Close-up view. Drag the plate into the incubator with the left mouse button. Press Q or E to turn it upside " +
            "down, agar side up, then let go on the shelf.",
            fresh, freshGrab, shelfZone, kit.Bench(0.39f, -0.62f, 0.16f), kit.Bench(0.39f, 0f, 0.08f), kit.Bench(0.05f, 0f, 0.45f));
        K.Call(s16.StepStartEvent, doorHinge.ToggleHinges);
        kit.ConfigurePoi((fresh, kitRot));

        kit.FinishSteps(s01, s02, s03, s04, s05, s06, s07, s08, s09, s10, s11, s12, s13, s14, s15, s16);
        kit.Log($"burner zone {burnerZone.transform.position}, flame {flameAt}, fresh plate {fresh.transform.position}, shelf {shelfZone.transform.position}");
    }

    /// <summary>The plate's lid socket ("Socket_Lid_Source", or "Socket_Lid.001" from the first export).</summary>
    private static Vector3 LidSocket(GameObject plate) =>
        plate.GetComponentsInChildren<Transform>(true).First(t => t.name.StartsWith("Socket_Lid")).position;

    /// <summary>A step that completes when `collider` (the loop tip, the towel) enters a trigger box at `at`.</summary>
    private static TriggerEnterStep Touch(K kit, string name, string title, string instruction, GameObject arrowAt,
        Collider collider, Vector3 at, Vector3 size)
    {
        var step = kit.Step<TriggerEnterStep>(name, title, instruction, arrowAt);
        step.transform.SetPositionAndRotation(at, kit.Rig.rotation);
        var box = step.gameObject.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        K.SetList(step, "collidersToPutInTrigger", new Object[] { collider });
        return step;
    }

    /// <summary>Lifts a Petri lid 6 cm and sets it down at `to` (lying beside the plate, or back on it).</summary>
    private static PourAction LidMove(K kit, GameObject lid, Vector3 to, bool open)
    {
        Vector3 from = open ? lid.transform.position : to;
        Transform lift = kit.Pose(lid.name + (open ? "_LiftOpen" : "_LiftClose"), from + kit.Up * 0.06f, lid.transform.rotation);
        Transform down = kit.Pose(lid.name + (open ? "_Aside" : "_OnPlate"), to, lid.transform.rotation);
        return K.Pour(lid, lift, down, null, 0f, null, 0f, pourSeconds: 0.1f, moveSeconds: 0.4f);
    }
}
