using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using K = LabSceneKit;

/// <summary>
/// Builds Assets/Scenes/GelElectrophoresis.unity on LabSceneKit: one bench with the gel kit (models from
/// Assets/Models/GelElectrophoresis) and 16 steps. Trigger: 10_RunGel (Run on the power supply). Surprise: the power supply
/// hops twice (Blender clip on SurpriseHop, attached with SurpriseRig).
/// Menu: Tools > Labs > Build Gel Electrophoresis. Rebuilds from MttAssay each time; never bakes lighting.
/// Only existing scripts are used: StepClickTarget, PoiAlignedSnap, PushButtonPress, PourAction (also as a plain
/// "move to a pose" for the pipette, lid and dye front), MeterDisplay, HingeController, SurpriseAnimation.
/// </summary>
public static class GelElectrophoresisSceneBuilder
{
    private const string ModelDir = "Assets/Models/GelElectrophoresis/";
    private const float WellX = -0.0385f;                       // Gel well position
    private static readonly float[] Lanes = { -0.025f, -0.015f, -0.005f, 0.005f };

    [MenuItem("Tools/Labs/Build Gel Electrophoresis")]
    public static void Build()
    {
        K.Build(new K.Spec
        {
            sceneName = "GelElectrophoresis",
            displayName = "Gel Electrophoresis",
            root = "Assets/GelElectrophoresis",
            modelDirs = new[] { ModelDir },
            triggerStepName = "10_RunGel",
            surpriseTargetName = "PowerSupply",
        }, BuildLab);
    }

    private static void BuildLab(K kit)
    {
        kit.RemapAtlas("GelLab");
        kit.PlaceBench(1.6f, 0.8f);
        Quaternion kitRot = kit.KitRotation;
        Material bufferMat = kit.MakeMaterial("M_Gel_Buffer", new Color(0.55f, 0.75f, 0.95f, 0.35f), 0f, 0.9f, true);
        Material glowMat = kit.MakeMaterial("M_Gel_UVGlow", new Color(0.55f, 0.25f, 1f, 0.45f), 0f, 0.6f, true,
            new Color(0.6f, 0.2f, 1.4f));

        // ---------------------------------------------------------------- props
        GameObject tank = kit.Prop("GelTank", "GelTank", kit.Bench(0f, 0.05f), collider: false, label: "Gel tank");
        Transform buffer = K.Child(tank, "GelTank_Buffer");
        K.SetMaterial(tank, "GelTank_Buffer", bufferMat);
        PourAction.SetLevel(buffer, 0f);

        GameObject tray = kit.Part("GelTray", "GelTray", "gel tray", kit.Bench(-0.34f, 0.05f), out GrabbableObject trayGrab);
        GameObject[] dyes = Enumerable.Range(1, 4).Select(i => K.Child(tray, $"GelTray_Dye{i}").gameObject).ToArray();
        GameObject dyeFront = K.Child(tray, "GelTray_DyeFront").gameObject;
        GameObject bands = K.Child(tray, "GelTray_Bands").gameObject;
        foreach (GameObject g in dyes.Append(dyeFront).Append(bands)) g.SetActive(false);
        SnapZoneNew trayZone = kit.Zone("Zone_GelInTank", tray, trayGrab, K.Socket(tank, "Socket_Tray"));
        Vector3 trayInTank = trayZone.transform.position;
        Vector3 WellInTank(int lane) => trayInTank + kitRot * K.B(new Vector3(WellX, Lanes[lane], 0.009f));

        GameObject lid = kit.Part("TankLid", "TankLid", "tank lid", kit.Bench(0f, 0.29f), out GrabbableObject lidGrab);
        SnapZoneNew lidZone = kit.Zone("Zone_Lid", lid, lidGrab, K.Socket(tank, "Socket_Lid"));

        GameObject bottle = kit.Prop("BufferBottle", "BufferBottle", kit.Bench(-0.62f, -0.18f), label: "Buffer");
        GameObject tipBox = kit.Prop("TipBox", "TipBox", kit.Bench(-0.44f, -0.24f), label: "Pipette tips");

        // Pipette standing in a small holder; the tip appears on it in step 4.
        Material holderMat = kit.MakeMaterial("M_Gel_Holder", new Color(0.25f, 0.27f, 0.3f));
        kit.Block("PipetteHolder", kit.Rig, kit.Bench(-0.28f, -0.24f, 0.025f), new Vector3(0.04f, 0.025f, 0.04f), holderMat,
            type: PrimitiveType.Cylinder, collider: false); // a unit cylinder is 2 tall, so this one is 5 cm
        GameObject pipette = kit.Prop("Micropipette", "Micropipette", kit.Bench(-0.28f, -0.24f, 0.056f), collider: false, label: "Micropipette");
        GameObject tip = kit.Spawn("PipetteTip", pipette.transform, "PipetteTip");
        tip.transform.localPosition = Vector3.zero;
        tip.SetActive(false);
        Transform pipetteHome = kit.Pose("Pipette_Home", pipette.transform.position, pipette.transform.rotation);
        // Its tip end (5 cm below the nozzle) just above a well.
        Transform PipetteAt(string name, Vector3 well) =>
            kit.Pose(name, well + kit.Up * (0.05f + 0.004f), pipette.transform.rotation);
        PourAction loadLadder = K.Pour(pipette, PipetteAt("Pipette_Well1", WellInTank(0)), pipetteHome, null, 0f, null, 0f,
            pourSeconds: 0.8f, moveSeconds: 0.6f);
        PourAction loadSamples = K.Pour(pipette, PipetteAt("Pipette_Well3", WellInTank(2)), pipetteHome, null, 0f, null, 0f,
            pourSeconds: 1.2f, moveSeconds: 0.6f);

        // Buffer pour: the bottle tilts over the left end of the tank and fills it.
        Quaternion tilt = Quaternion.AngleAxis(-110f, kit.Fwd) * kitRot;
        Vector3 bottleUp = tilt * K.B(Vector3.forward);
        Transform pourPose = kit.Pose("Bottle_Pour", kit.Bench(-0.10f, 0.05f, 0.13f) - bottleUp * 0.215f, tilt);
        Transform bottleHome = kit.Pose("Bottle_Home", bottle.transform.position, bottle.transform.rotation);
        PourAction pourBuffer = K.Pour(bottle, pourPose, bottleHome, null, 0f, buffer, 1f, pourSeconds: 2f, moveSeconds: 0.6f);

        GameObject imager = kit.Prop("UVImager", "UVImager", kit.Bench(-0.55f, 0.17f), collider: false, label: "UV imager");
        SnapZoneNew imagerZone = kit.Zone("Zone_GelOnImager", tray, trayGrab, K.Socket(imager, "Socket_Gel"));
        GameObject uvGlow = kit.Block("UVGlow", imager.transform, K.BPoint(imager, new Vector3(0f, 0f, 0.0628f)),
            new Vector3(0.24f, 0.0006f, 0.18f), glowMat, collider: false);
        uvGlow.SetActive(false);
        GameObject uvSwitch = K.Child(imager, "UVImager_Switch").gameObject;
        HingeController switchFlip = K.Hinge(uvSwitch, uvSwitch.transform, uvSwitch.transform.InverseTransformDirection(kit.Right), 18f);

        // ---------------------------------------------------------------- power supply (surprise target)
        // The animated body has no imported sockets, so use fixed model coordinates.
        var supply = new GameObject("PowerSupply");
        supply.transform.SetParent(kit.Rig, false);
        supply.transform.SetPositionAndRotation(kit.Bench(0.43f, 0.12f), kitRot);
        var surprise = supply.AddComponent<SurpriseAnimation>();
        Transform hop = SurpriseRig.Attach(surprise, ModelDir + "PowerSupply.fbx", supply.transform, new Transform[0]);

        GameObject run = Button(kit, supply, "PowerSupply_RunButton", out PushButtonPress runPress);
        GameObject stop = Button(kit, supply, "PowerSupply_StopButton", out PushButtonPress stopPress);
        TextMeshPro screen = K.Text("Display", hop, K.BPoint(supply, new Vector3(-0.0475f, -0.1227f, 0.0795f)) - kit.Fwd * 0.0004f, kit.Rig.rotation,
            "0 V", new Vector2(0.08f, 0.032f), 0.3f);
        screen.alignment = TextAlignmentOptions.Center;
        screen.color = new Color(0.35f, 1f, 0.5f);
        var meter = screen.gameObject.AddComponent<MeterDisplay>();
        K.Set(meter, "display", screen);

        GameObject leadBlack = kit.Part("LeadBlack", "LeadBlack", "black lead", kit.Bench(0.20f, -0.24f), out GrabbableObject blackGrab);
        GameObject leadRed = kit.Part("LeadRed", "LeadRed", "red lead", kit.Bench(0.28f, -0.24f), out GrabbableObject redGrab);
        SnapZoneNew blackZone = kit.Zone("Zone_BlackJack", leadBlack, blackGrab, K.BPoint(supply, new Vector3(-0.07f, -0.128f, 0.035f)), parent: hop);
        SnapZoneNew redZone = kit.Zone("Zone_RedJack", leadRed, redGrab, K.BPoint(supply, new Vector3(-0.035f, -0.128f, 0.035f)), parent: hop);
        // Plugged-in leads ride on the power supply, so they stay in their jacks if it hops.
        UnityEventTools.AddObjectPersistentListener<Transform>(K.OnSnap(blackZone), leadBlack.transform.SetParent, hop);
        UnityEventTools.AddObjectPersistentListener<Transform>(K.OnSnap(redZone), leadRed.transform.SetParent, hop);

        // Electrolysis bubbles at both electrodes (more at the black cathode), both groups see them.
        ParticleSystem bubblesBlack = Bubbles(kit, tank.transform, K.BPoint(tank, new Vector3(-0.135f, 0f, 0.012f)), 60f);
        ParticleSystem bubblesRed = Bubbles(kit, tank.transform, K.BPoint(tank, new Vector3(0.135f, 0f, 0.012f)), 30f);

        // Dye front runs three quarters of the gel during the time-lapse; the pose rides on the tray.
        Transform frontEnd = kit.Pose("DyeFront_End", K.BPoint(tray, new Vector3(WellX + 0.06f, 0f, 0.009f)),
            dyeFront.transform.rotation, tray.transform);
        const float runSeconds = 6f;
        PourAction moveFront = K.Pour(dyeFront, frontEnd, frontEnd, null, 0f, null, 0f, pourSeconds: 0f, moveSeconds: runSeconds - 0.5f);

        // After the run, the lid lifts off and the tray can be picked up again.
        Transform lidLift = kit.Pose("Lid_Lift", lidZone.transform.position + kit.Up * 0.12f, kitRot);
        Transform lidAside = kit.Pose("Lid_Aside", lid.transform.position, lid.transform.rotation);
        PourAction liftLid = K.Pour(lid, lidLift, lidAside, null, 0f, null, 0f, pourSeconds: 0.2f, moveSeconds: 0.5f);
        PourAction freeTray = K.Pour(tray, null, null, null, 0f, null, 0f, pourSeconds: 0f, regrabbable: true);

        // ---------------------------------------------------------------- steps
        var s01 = kit.WalkStep("01_WalkToBench", "Go to the Lab Bench", "Walk up to the lab bench.", tank);
        var s02 = kit.PoiStep("02_PlaceGel", "Place the Gel in the Tank",
            "Close-up view. Drag the gel tray into the tank with the left mouse button. Press Q or E to lay it flat with " +
            "the wells at the black (-) end, on the left, then let go.",
            tray, trayGrab, trayZone, kit.Bench(-0.16f, -0.50f, 0.30f), kit.Bench(-0.16f, 0.05f, 0.03f),
            kit.Bench(-0.45f, 0.05f, 0.40f), K.B(Vector3.left));
        kit.ConfigurePoi((tray, Quaternion.AngleAxis(90f, kit.Fwd) * kitRot));
        var s03 = kit.ClickStep("03_PourBuffer", "Pour the Buffer",
            "Click the buffer bottle to pour 1X TAE buffer over the gel.", bottle, pourBuffer.Pour);
        var s04 = kit.ClickStep("04_AttachTip", "Put On a Pipette Tip",
            "Click the tip box to put a fresh tip on the pipette.", tipBox);
        K.SetActive(K.Click(tipBox, s04), tip, true);
        var s05 = kit.ClickStep("05_LoadLadder", "Load the DNA Ladder",
            "Click the gel to load the DNA ladder into well 1.", tray, loadLadder.Pour);
        K.SetActive(K.Click(tray, s05), dyes[0], true);
        var s06 = kit.ClickStep("06_LoadSamples", "Load the Samples",
            "Click the gel to load samples A, B and C into wells 2, 3 and 4.", tray, loadSamples.Pour);
        UnityEvent samples = K.Click(tray, s06);
        for (int i = 1; i < 4; i++) K.SetActive(samples, dyes[i], true);
        var s07 = kit.SnapStep("07_CloseLid", "Put the Lid On",
            "Put the lid on the tank, with its black jack over the black end.", lid, lidGrab, lidZone);
        var s08 = kit.SnapStep("08_ConnectBlackLead", "Connect the Black Lead",
            "Plug the black lead into the black jack on the power supply.", leadBlack, blackGrab, blackZone);
        var s09 = kit.SnapStep("09_ConnectRedLead", "Connect the Red Lead",
            "Plug the red lead into the red jack on the power supply.", leadRed, redGrab, redZone);
        var s10 = kit.ClickStep("10_RunGel", "Start the Run", "Press Run on the power supply.", run,
            runPress.Press, bubblesBlack.Play, bubblesRed.Play);
        UnityEventTools.AddStringPersistentListener(K.Click(run, s10), meter.ShowText, "120 V");
        var s11 = kit.ClickStep("11_CheckBubbles", "Check for Bubbles",
            "Click the tank to check that bubbles are rising from both electrodes.", lid);
        var s12 = kit.Step<WaitAndAutoCompleteStep>("12_WatchDyeFront", "Let the Gel Run",
            "Time-lapse: the blue dye moves toward the red (+) end. Wait until it is three quarters of the way down.", tray);
        K.Set(s12, "timeToAutoComplete", runSeconds);
        foreach (GameObject d in dyes) K.SetActive(s12.StepStartEvent, d, false);
        K.SetActive(s12.StepStartEvent, dyeFront, true);
        K.Call(s12.StepStartEvent, moveFront.Pour);
        var s13 = kit.ClickStep("13_StopRun", "Stop the Run", "Press Stop on the power supply.", stop,
            stopPress.Press, bubblesBlack.Stop, bubblesRed.Stop);
        UnityEventTools.AddStringPersistentListener(K.Click(stop, s13), meter.ShowText, "0 V");
        var s14 = kit.ClickStep("14_RemoveLid", "Take the Lid Off", "Click the lid to lift it off the tank.", lid,
            liftLid.Pour, freeTray.Pour);
        var s15 = kit.SnapStep("15_MoveGelToImager", "Move the Gel to the UV Imager",
            "Pick up the gel tray and set it on the UV imager.", tray, trayGrab, imagerZone);
        var s16 = kit.ClickStep("16_ViewBands", "Look at the Bands",
            "Flip the switch on the UV imager to see the DNA bands.", uvSwitch, switchFlip.ToggleHinges);
        UnityEvent uvOn = K.Click(uvSwitch, s16);
        K.SetActive(uvOn, uvGlow, true);
        K.SetActive(uvOn, bands, true);

        kit.FinishSteps(s01, s02, s03, s04, s05, s06, s07, s08, s09, s10, s11, s12, s13, s14, s15, s16);
        kit.Log($"tank {tank.transform.position}, supply {supply.transform.position}, tray in tank {trayInTank}");
    }

    private static GameObject Button(K kit, GameObject supply, string name, out PushButtonPress press)
    {
        GameObject cap = K.Child(supply, name).gameObject;
        PlaceButtonOnFront(cap);
        K.FitBox(cap, cap.AddComponent<BoxCollider>(), 1.4f);
        press = cap.AddComponent<PushButtonPress>();
        K.Set(press, "localPressDirection", cap.transform.InverseTransformDirection(kit.Fwd));
        K.Set(press, "travel", 0.004f);
        return cap;
    }

    /// <summary>
    /// The surprise FBX keeps the button caps in Blender coordinates under its unrotated SurpriseHop, which put them
    /// 12 cm under the bench top where no click could reach them (found by the playtest, 2026-12-13). This moves a
    /// cap to its place on the front panel, upright, so its press goes into the case.
    /// </summary>
    public static void PlaceButtonOnFront(GameObject cap)
    {
        // The surprise clip also keys the caps at those Blender values, so once it played they went back under the
        // bench. Under a "FrontPanel" child of the hop the clip no longer finds them, and they ride along with the hop.
        Transform hop = cap.transform.parent;
        if (hop.name == "FrontPanel") return; // already moved
        Transform panel = hop.Find("FrontPanel");
        if (panel == null)
        {
            panel = new GameObject("FrontPanel").transform;
            panel.SetParent(hop, false);
        }
        Vector3 blender = cap.transform.localPosition;
        cap.transform.SetParent(panel, false);
        cap.transform.localPosition = blender.y < -0.05f ? K.B(blender) : blender;
        cap.transform.localRotation = Quaternion.identity;
    }

    private static ParticleSystem Bubbles(K kit, Transform parent, Vector3 at, float rate)
    {
        var go = new GameObject("ElectrodeBubbles");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(at, kit.Rig.rotation);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = 0.7f;
        main.startSpeed = 0f;
        main.startSize = 0.0012f;
        main.gravityModifier = -0.01f;   // they rise to the buffer surface
        main.maxParticles = 120;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new Color(1f, 1f, 1f, 0.8f);
        var emission = ps.emission;
        emission.rateOverTime = rate;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(0.002f, 0.002f, 0.11f);   // along the electrode wire
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
            "Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat");
        return ps;
    }
}
