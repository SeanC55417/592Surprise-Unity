using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using K = LabSceneKit;

/// <summary>
/// Builds Assets/Scenes/FlameTest.unity (lab 12, flame test / emission spectra) with LabSceneKit. Models come from
/// Assets/Models/FlameTest; the notebook is the shared one (Assets/Models/LabShared).
/// Menu: Tools > Labs > Build Flame Test. Safe to run again (it rebuilds from MttAssay). See Assets/FlameTest/README.md.
/// No lab-specific runtime scripts: the loop, striker and goggles move with PourAction (no liquid, just poses), the gas
/// tap lever and notebook cover are HingeController, and the flame colours are three flames swapped with SetActive.
/// </summary>
public static class FlameTestSceneBuilder
{
    private const string Models = "Assets/Models/FlameTest/";
    private const string Shared = "Assets/Models/LabShared/"; // shared models
    private static readonly Vector3 LoopTip = new(0.1834f, 0f, 0f);    // WireLoop/Socket_Tip (Blender)
    private static readonly Vector3 MouthLocal = new(0f, 0f, 0.150f);      // BunsenBurner/Socket_Mouth (Blender)
    private static readonly Vector3 TapToBurner = new(0.24f, -0.02f, 0.006f); // GasTap/Socket_Burner (Blender)

    [MenuItem("Tools/Labs/Build Flame Test")]
    public static void Build() => K.Build(new K.Spec
    {
        sceneName = "FlameTest",
        displayName = "Flame Test",
        root = "Assets/FlameTest",
        modelDirs = new[] { Models },
        triggerStepName = "06_IgniteBurner",
        surpriseTargetName = "BunsenBurner",
    }, Lab);

    private static void Lab(K kit)
    {
        kit.RemapAtlas("FlameTest");
        kit.PlaceBench(1.6f, 0.75f);
        Vector3 up = kit.Up, fwd = kit.Fwd, right = kit.Right;
        Quaternion q = kit.KitRotation;

        Material blueOut = Flame(kit, "Blue", new Color(0.35f, 0.55f, 1f, 0.45f), new Color(0.4f, 0.7f, 2.2f));
        Material blueIn = Flame(kit, "BlueInner", new Color(0.6f, 0.8f, 1f, 0.6f), new Color(0.8f, 1.2f, 2.6f));
        Material cuOut = Flame(kit, "Copper", new Color(0.2f, 0.95f, 0.65f, 0.5f), new Color(0.3f, 2.2f, 1.3f));
        Material liOut = Flame(kit, "Lithium", new Color(1f, 0.15f, 0.22f, 0.5f), new Color(2.4f, 0.25f, 0.35f));

        // ---------------------------------------------------------------- burner station
        GameObject mat = kit.Prop("HeatMat", "HeatMat", kit.Bench(0.30f, 0.10f), label: "Heat mat");
        Vector3 burnerSpot = K.Socket(mat, "Socket_Burner");
        GameObject tap = kit.Prop("GasTap", "GasTap", kit.Bench(0f, 0f), collider: false, label: "Gas tap");
        tap.transform.position += burnerSpot - K.BPoint(tap, TapToBurner); // hose end meets the burner's inlet
        GameObject hose = K.Child(tap, "GasTap_Hose").gameObject;
        hose.SetActive(false);                                               // connected once the burner is placed
        Transform lever = K.Child(tap, "GasTap_Lever");
        HingeController leverTurn = K.Hinge(lever.gameObject, lever, K.BLocalDir(tap, lever, Vector3.forward), 90f, 240f);

        // Burner: the surprise target. Its mesh comes in with the Blender clip (SurpriseRig); the flames ride on it.
        var burner = new GameObject("BunsenBurner");
        burner.transform.SetParent(kit.Rig, false);
        burner.transform.SetPositionAndRotation(kit.Bench(0.56f, -0.18f), q);
        var surprise = burner.AddComponent<SurpriseAnimation>();
        Transform hop = SurpriseRig.Attach(surprise, Models + "BunsenBurner.fbx", burner.transform, new Transform[0]);
        var burnerBox = burner.AddComponent<BoxCollider>();
        K.FitBox(burner, burnerBox, 1f);
        var burnerBody = burner.AddComponent<Rigidbody>();
        burnerBody.mass = 0.5f;
        burnerBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var burnerGrab = burner.AddComponent<GrabbableObject>();
        burnerGrab.objectName = "Bunsen burner";
        burnerGrab.canGrab = burnerGrab.canEquip = burnerGrab.canSnap = true;
        burnerGrab.rb = burnerBody;
        burnerGrab.inSnapPosition = false;
        burnerGrab.belowHeightThreshold = true;
        burnerGrab.heightThreshold = kit.FloorY + 0.2f;
        burnerGrab.onFloorDurationUntilRespawn = 0.05f;
        SnapZoneNew burnerZone = kit.Zone("Zone_BurnerOnMat", burner, burnerGrab, burnerSpot);
        // Include the flame in the click target without changing the mat's snap zone.
        burnerBox.center += Vector3.up * 0.045f;
        burnerBox.size += Vector3.up * 0.09f;
        UnityEventTools.AddBoolPersistentListener(K.OnSnap(burnerZone), hose.SetActive, true);

        // The animated FBX carries no sockets (labanim drops them), so the flame mount sits at the barrel's mouth:
        // Blender Socket_Mouth (0, 0, 0.150) in the hop's own frame.
        var mouth = new GameObject("FlameMount").transform;
        mouth.SetParent(hop, false);
        mouth.localPosition = K.B(MouthLocal);
        mouth.localRotation = Quaternion.identity;
        mouth.localScale = new Vector3(1.8f, 1.15f, 1.8f);
        GameObject flameBlue = FlameObject(kit, "Flame_Blue", mouth, blueOut, blueIn);
        GameObject flameCu = FlameObject(kit, "Flame_Copper", mouth, cuOut, blueIn);
        GameObject flameLi = FlameObject(kit, "Flame_Lithium", mouth, liOut, blueIn);
        // Positions below are where the burner will be once it stands on the mat.
        Vector3 mouthOnMat = burnerSpot + (mouth.position - burner.transform.position);
        Vector3 hotZone = mouthOnMat + up * 0.034f;

        GameObject striker = kit.Prop("Striker", "Striker", kit.Bench(0.48f, 0.06f), label: "Striker");
        Vector3 cupLocal = K.B(new Vector3(-0.072f, 0.006f, 0.004f));
        Quaternion strikeRot = Quaternion.AngleAxis(-60f, fwd) * q; // cup end tipped down over the mouth
        Transform strikePose = kit.Pose("Striker_StrikePose", mouthOnMat + up * 0.02f - strikeRot * cupLocal, strikeRot);
        Transform strikerRest = kit.Pose("Striker_RestPose", striker.transform.position, striker.transform.rotation);
        PourAction strike = K.Pour(striker, strikePose, strikerRest, null, 0f, null, 0f, null, 0.15f, false, 0.25f);

        // ---------------------------------------------------------------- loop, HCl, salts
        GameObject beaker = kit.Prop("HClBeaker", "HClBeaker", kit.Bench(-0.34f, 0.06f), label: "HCl");
        GameObject dishA = kit.Prop("SaltDish_A", "SaltDish_A", kit.Bench(-0.20f, 0.06f), label: "Sample A");
        GameObject dishB = kit.Prop("SaltDish_B", "SaltDish_B", kit.Bench(-0.06f, 0.06f), label: "Sample B");
        GameObject loop = kit.Prop("WireLoop", "WireLoop", kit.Bench(-0.30f, -0.22f, 0.005f), label: "Wire loop");
        Transform loopRest = kit.Pose("Loop_RestPose", loop.transform.position, loop.transform.rotation);
        Vector3 dipDir = (-up + fwd * 0.35f - right * 0.2f).normalized;  // tip down into a dish or beaker
        Vector3 flameDir = (fwd - up * 0.15f + right * 0.1f).normalized; // held in from the front
        PourAction LoopVisit(string name, Vector3 at, Vector3 dir, float hold)
        {
            Quaternion rot = K.AlignRotation(Vector3.right, dir, Vector3.forward, up);
            Transform pose = kit.Pose("Loop_" + name, at - rot * K.B(LoopTip), rot);
            return K.Pour(loop, pose, loopRest, null, 0f, null, 0f, null, hold);
        }
        PourAction dipHcl1 = LoopVisit("DipHCl", K.Socket(beaker, "Socket_Dip"), dipDir, 0.8f);
        PourAction dipHcl2 = LoopVisit("DipHCl2", K.Socket(beaker, "Socket_Dip"), dipDir, 0.8f);
        PourAction burnClean = LoopVisit("BurnClean", hotZone, flameDir, 1.5f);
        PourAction dipA = LoopVisit("DipA", K.Socket(dishA, "Socket_Dip"), dipDir, 0.6f);
        PourAction holdA = LoopVisit("FlameA", hotZone, flameDir, 2.0f);
        PourAction dipB = LoopVisit("DipB", K.Socket(dishB, "Socket_Dip"), dipDir, 0.6f);
        PourAction holdB = LoopVisit("FlameB", hotZone, flameDir, 2.0f);

        GameObject goggles = kit.Prop("Goggles", "Goggles", kit.Bench(0.12f, -0.26f), label: "Goggles");
        Transform faceSpot = kit.Pose("Goggles_FaceSpot", kit.P(0f, 1.55f, -0.85f), q); // up to the player's eyes, then hidden
        PourAction putOn = K.Pour(goggles, faceSpot, null, null, 0f, null, 0f, null, 0.05f, false, 0.6f);
        UnityEventTools.AddBoolPersistentListener(putOn.onPoured, goggles.SetActive, false);

        // Spectroscope: a close-up. It lies on the bench on the flame's line and is fitted level, slit toward the flame.
        Quaternion inPlane90 = Quaternion.AngleAxis(90f, fwd);
        float flameZ = kit.Rig.InverseTransformPoint(hotZone).z;
        GameObject scope = kit.Part("Spectroscope", "Spectroscope", "Spectroscope", kit.Bench(0.66f, flameZ), out GrabbableObject scopeGrab);
        SnapZoneNew scopeZone = kit.Zone("Zone_SpectroscopeAtFlame", scope, scopeGrab, hotZone + right * 0.105f);

        GameObject chart = kit.Prop("SpectraChart", "SpectraChart", kit.Bench(-0.56f, 0.22f), label: "Flame colour chart");
        GameObject notebook = kit.Prop(Shared + "LabNotebook.fbx", "LabNotebook", kit.Bench(-0.52f, -0.20f, 0.0005f), label: "Lab notebook");
        Transform cover = K.Child(notebook, "LabNotebook_Cover");
        HingeController coverTurn = K.Hinge(notebook, cover, -K.BLocalDir(notebook, cover, Vector3.up), -180f, 225f);
        Quaternion page = Quaternion.LookRotation(-up, K.BDir(notebook, Vector3.up));
        string[] rows = { "Sample A   blue-green   Cu", "Sample B   crimson red   Li" };
        var rowObjects = new GameObject[rows.Length];
        for (int i = 0; i < rows.Length; i++)
            rowObjects[i] = K.Text($"Notebook_Row{i + 1}", notebook.transform, K.BPoint(notebook, new Vector3(0f, 0.060f - 0.015f * i, 0.0108f)),
                page, rows[i], new Vector2(0.15f, 0.012f), active: false).gameObject;

        // ---------------------------------------------------------------- steps
        var s01 = kit.WalkStep("01_WalkToBench", "Go to the Lab Bench", "Use WASD to walk to the bench. Move the mouse to look around.", mat);
        var s02 = Visit(kit, "02_PutOnGoggles", "Put On Goggles", "Click the safety goggles to put them on.", goggles, putOn);
        var s03 = kit.SnapStep("03_PlaceBurner", "Place the Burner",
            "Aim at the burner and press E. Aim at the heat mat and press E again, or drag the burner onto the mat.", burner, burnerGrab, burnerZone);
        var s04 = kit.ClickStep("04_OpenGasTap", "Open the Gas Tap", "Click the gas tap lever to turn the gas on.",
            lever.gameObject, leverTurn.ToggleHinges);
        var s05 = Visit(kit, "05_CleanLoopInHCl", "Clean the Loop", "Click the HCl beaker to dip the wire loop in the acid.", beaker, dipHcl1);
        var s06 = kit.ClickStep("06_IgniteBurner", "Light the Burner", "Click the striker to light the burner.", striker,
            strike.Pour);
        K.SetActive(K.Click(striker, s06), flameBlue, true);
        var s07 = Visit(kit, "07_BurnLoopClean", "Burn the Loop Clean",
            "Click the flame to hold the loop in it until the flame shows no colour.", burner, burnClean);
        var s08 = Visit(kit, "08_DipSampleA", "Dip in Sample A", "Click dish A to pick up a little of the salt on the loop.", dishA, dipA);
        var s09 = Visit(kit, "09_FlameSampleA", "Flame Sample A", "Click the flame to hold the loop in it, and note the colour.",
            burner, holdA);
        UnityEvent swapA = K.Click(burner, s09);
        K.SetActive(swapA, flameBlue, false);
        K.SetActive(swapA, flameCu, true);
        var s10 = kit.PoiStep("10_ViewSpectroscope", "View the Spectrum",
            "Drag the spectroscope to the right of the flame. Hold Q or E to turn it level with the slit facing the flame, then release.",
            scope, scopeGrab, scopeZone,
            hotZone - fwd * 0.75f + up * 0.10f + right * 0.15f, hotZone + right * 0.15f, hotZone + up * 0.32f - right * 0.25f);
        var s11 = kit.ClickStep("11_MatchLines", "Match the Lines", "Compare Sample A with the chart on the left. Click the chart to put the spectroscope back.", chart);
        Transform scopeRest = kit.Pose("Spectroscope_RestPose", scope.transform.position, scope.transform.rotation);
        var putAway = K.Pour(scope, null, scopeRest, null, 0f, null, 0f, pourSeconds: 0f, moveSeconds: 0.45f);
        K.Call(s11.StepCompleteEvent, putAway.Pour);
        var s12 = Visit(kit, "12_CleanLoopAgain", "Clean the Loop Again", "Click the HCl beaker to clean the loop before the next salt.",
            beaker, dipHcl2);
        UnityEvent reset = K.Click(beaker, s12);
        K.SetActive(reset, flameCu, false);
        K.SetActive(reset, flameBlue, true);
        var s13 = Visit(kit, "13_DipSampleB", "Dip in Sample B", "Click dish B to pick up a little of the salt on the loop.", dishB, dipB);
        var s14 = Visit(kit, "14_FlameSampleB", "Flame Sample B", "Click the flame to hold the loop in it, and note the colour.",
            burner, holdB);
        UnityEvent swapB = K.Click(burner, s14);
        K.SetActive(swapB, flameBlue, false);
        K.SetActive(swapB, flameLi, true);
        var s15 = kit.ClickStep("15_RecordColors", "Record the Colours", "Click the notebook to write down both flame colours.",
            notebook, coverTurn.ToggleHinges);
        foreach (GameObject row in rowObjects) K.SetActive(K.Click(notebook, s15), row, true);

        kit.ConfigurePoi((scope, inPlane90 * q));
        kit.FinishSteps(s01, s02, s03, s04, s05, s06, s07, s08, s09, s10, s11, s12, s13, s14, s15);
        kit.Log($"burner spot {burnerSpot}, hot zone {hotZone}, tap {tap.transform.position}");
    }

    /// <summary>
    /// A click step that runs a PourAction (here: a move to a pose and back) and completes when it ends. The clickable
    /// can't be clicked again while it runs.
    /// </summary>
    private static CompleteOnFunctionStep Visit(K kit, string name, string title, string instruction, GameObject clickable, PourAction visit)
    {
        var step = kit.Step<CompleteOnFunctionStep>(name, title, instruction, clickable);
        UnityEvent click = K.Click(clickable, step);
        K.Call(click, visit.Pour);
        Collider col = clickable.GetComponent<Collider>();
        K.SetEnabled(click, col, false);
        K.SetEnabled(visit.onPoured, col, true);
        UnityEventTools.AddPersistentListener(visit.onPoured, step.CompleteStep);
        return step;
    }

    private static Material Flame(K kit, string name, Color color, Color glow) =>
        kit.MakeMaterial("M_Flame_" + name, color, 0f, 0f, true, glow);

    /// <summary>One flame (outer and inner cone) on the burner mouth, hidden until a click shows it.</summary>
    private static GameObject FlameObject(K kit, string name, Transform mouth, Material outer, Material inner)
    {
        GameObject f = kit.Spawn("BurnerFlame", mouth, name);
        f.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        K.SetMaterial(f, null, outer);
        K.SetMaterial(f, "BurnerFlame_Inner", inner);
        foreach (Renderer r in f.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        f.SetActive(false);
        return f;
    }
}
