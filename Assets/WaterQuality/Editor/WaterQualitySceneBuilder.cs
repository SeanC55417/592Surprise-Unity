using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using K = LabSceneKit;

/// <summary>
/// Builds Assets/Scenes/WaterQuality.unity on LabSceneKit: the water-quality kit (models from Assets/Models/WaterQuality)
/// on a bench, and the 16 lab steps. Menu: Tools > Water Quality > Build Scene. Safe to run again.
/// Lab logic uses only shared scripts: StepClickTarget, PoiAlignedSnap, PushButtonPress, MeterDisplay, PourAction,
/// SurpriseAnimation + SurpriseRig. There is no water-quality runtime script.
/// </summary>
public static class WaterQualitySceneBuilder
{
    private const string ModelDir = "Assets/Models/WaterQuality/";

    // Playtest 2026-12-13: the bottle could not reach the first dip box past the tank's front wall, and the close-up
    // for standing the tube looked at the holder through the waste bucket. Bench (x, z, above) for the view points.
    public static readonly Vector3 DipSize = new(0.5f, 0.25f, 0.37f);
    public static readonly Vector3 DipCenter = new(0f, 0.06f, -0.055f);
    public static readonly Vector3 TubeViewFrom = new(0.30f, -0.50f, 0.62f);
    public static readonly Vector3 TubeViewAt = new(0.72f, 0.10f, 0.12f);
    public static readonly Vector3 TubePanel = new(0.62f, 0.30f, 0.70f);

    [MenuItem("Tools/Water Quality/Build Scene")]
    public static void Build() => K.Build(new K.Spec
    {
        sceneName = "WaterQuality",
        displayName = "Water Quality",
        root = "Assets/WaterQuality",
        modelDirs = new[] { ModelDir },
        triggerStepName = "09_ReadPh",
        surpriseTargetName = "SurpriseFish",
    }, BuildLab);

    private static void BuildLab(K kit)
    {
        kit.RemapAtlas("WaterQuality");
        kit.PlaceBench(1.9f, 0.75f);
        kit.PanelAt = kit.Bench(-0.30f, 0.25f, 0.62f);
        Vector3 up = kit.Up, right = kit.Right, fwd = kit.Fwd;
        Quaternion upright = kit.KitRotation;
        Material water = kit.MakeMaterial("M_WaterQuality_Water", new Color(0.42f, 0.6f, 0.64f, 0.45f), 0f, 0.9f, true);
        Material sample = kit.MakeMaterial("M_WaterQuality_Sample", new Color(0.55f, 0.53f, 0.33f, 0.55f), 0f, 0.85f, true);

        // ---------------------------------------------------------- equipment that stays put
        GameObject tank = Fixed(kit, "RiverTank", kit.Bench(-0.62f, 0.12f), "River water");
        K.SetMaterial(tank, "RiverTank_Water", water);
        GameObject meter = kit.Prop("PhMeter", "PhMeter", kit.Bench(0.08f, 0.18f), label: "pH meter"); // not static: its buttons move
        var meterBox = meter.GetComponent<BoxCollider>(); // only the body under the sloped panel, so clicks reach the buttons
        meterBox.center = new Vector3(0f, 0.015f, 0f);
        meterBox.size = new Vector3(0.2f, 0.03f, 0.16f);
        GameObject holder = Fixed(kit, "TubeHolder", kit.Bench(0.80f, 0.12f), "Tube holder");
        GameObject bucket = Fixed(kit, "WasteBucket", kit.Bench(0.78f, -0.17f), "Waste");
        GameObject sheet = Fixed(kit, "DataSheet", kit.Bench(0.45f, -0.20f), "Data sheet");
        Fixed(kit, "BenchDecor", kit.Bench(0.55f, 0.29f));
        GameObject rinse = Fixed(kit, "Beaker_Rinse", kit.Bench(0.02f, -0.10f), "Rinse water");
        GameObject ph7 = Fixed(kit, "Beaker_Ph7", kit.Bench(0.13f, -0.10f), "pH 7 buffer");
        GameObject ph4 = Fixed(kit, "Beaker_Ph4", kit.Bench(0.24f, -0.10f), "pH 4 buffer");

        // ---------------------------------------------------------- parts the player handles
        GameObject bottle = kit.Part("SampleBottle", "SampleBottle", "Sample bottle", kit.Bench(-0.42f, -0.22f), out var bottleGrab);
        GameObject beaker = kit.Part("Beaker_Sample", "Beaker_Sample", "Sample beaker", kit.Bench(-0.18f, -0.08f), out var beakerGrab);
        GameObject probe = kit.Part("PhProbe", "PhProbe", "pH probe", K.Socket(meter, "Socket_ProbeRest"), out var probeGrab,
            restOnBench: false);
        // The tube lies on the bench on the holder line (the POI plane depth), axis left to right; the player stands it up.
        Quaternion lying = Quaternion.AngleAxis(90f, fwd) * upright;
        GameObject tube = kit.Part("TurbidityTube", "TurbidityTube", "Turbidity tube", kit.Bench(0.71f, 0.12f, 0.0265f), out var tubeGrab,
            lying, restOnBench: false);
        beakerGrab.canGrab = probeGrab.canGrab = false; // their steps unlock them
        beakerGrab.rb.isKinematic = probeGrab.rb.isKinematic = true;
        probe.GetComponent<BoxCollider>().size = new Vector3(0.035f, 0.175f, 0.035f);
        K.Set(probeGrab, "kinematicOnRespawn", true);
        foreach (var part in new[] { bottleGrab, probeGrab, beakerGrab })
        {
            part.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            part.belowHeightThreshold = true;
            part.heightThreshold = kit.FloorY + 0.2f;
            part.onFloorDurationUntilRespawn = 0.05f;
        }

        Transform beakerLiquid = K.Child(beaker, "Beaker_Sample_Liquid");
        Transform tubeWater = K.Child(tube, "TurbidityTube_Water");
        PourAction.SetLevel(beakerLiquid, 0f);
        PourAction.SetLevel(tubeWater, 0f);
        K.SetMaterial(beaker, "Beaker_Sample_Liquid", sample);
        K.SetMaterial(tube, "TurbidityTube_Water", sample);

        // Probe zones put the tip 12 mm above each beaker's bottom.
        SnapZoneNew zRinse = kit.Zone("Zone_Rinse", probe, probeGrab, rinse.transform.position + up * 0.012f);
        SnapZoneNew zPh7 = kit.Zone("Zone_Ph7", probe, probeGrab, ph7.transform.position + up * 0.012f);
        SnapZoneNew zPh4 = kit.Zone("Zone_Ph4", probe, probeGrab, ph4.transform.position + up * 0.012f);
        SnapZoneNew zSample = kit.Zone("Zone_SampleProbe", probe, probeGrab, beaker.transform.position + up * 0.012f);
        SnapZoneNew zRest = kit.Zone("Zone_ProbeRest", probe, probeGrab, probe.transform.position);
        SnapZoneNew zTube = kit.Zone("Zone_TubeHolder", tube, tubeGrab, K.Socket(holder, "Socket_Tube"));

        // ---------------------------------------------------------- pours: snap upright beside the target, tip, set down
        PourAction Pour(GameObject container, SnapZoneNew startZone, float mouthHeight, Vector3 mouthAt, float tilt,
            Transform from, float fromAfter, Transform to, float toAfter)
        {
            Quaternion tipped = Quaternion.AngleAxis(tilt, fwd) * upright; // the top swings toward +X (right)
            Transform pose = kit.Pose(container.name + "_PourPose_" + startZone.name, mouthAt - tipped * Vector3.up * mouthHeight, tipped);
            Transform down = kit.Pose(container.name + "_SetDown_" + startZone.name, container.transform.position, upright);
            GameObject stream = kit.Block(container.name + "_Stream_" + startZone.name, kit.Rig, mouthAt + right * 0.004f - up * 0.07f,
                new Vector3(0.008f, 0.07f, 0.008f), sample, type: PrimitiveType.Cylinder, collider: false);
            stream.SetActive(false);
            PourAction pour = K.Pour(container, pose, down, from, fromAfter, to, toAfter, stream);
            K.Call(K.OnSnap(startZone), pour.Pour);
            return pour;
        }

        Vector3 beakerTop = beaker.transform.position + up * 0.09f;
        SnapZoneNew zBottlePour = kit.Zone("Zone_BottlePour", bottle, bottleGrab, beakerTop + up * 0.10f - right * 0.10f);
        var fillBeaker = Pour(bottle, zBottlePour, 0.142f, beakerTop + up * 0.03f - right * 0.012f, -110f, null, 0f, beakerLiquid, 0.8f);

        Vector3 tubeTop = zTube.snapPoint.position + up * 0.45f;
        SnapZoneNew zTubePour = kit.Zone("Zone_TubePour", beaker, beakerGrab, tubeTop + up * 0.02f - right * 0.11f);
        var fillTube = Pour(beaker, zTubePour, 0.09f, tubeTop + up * 0.025f - right * 0.015f, -105f, beakerLiquid, 0.25f, tubeWater, 38f / 42f);

        Vector3 bucketTop = bucket.transform.position + up * 0.18f;
        SnapZoneNew zWastePour = kit.Zone("Zone_WastePour", beaker, beakerGrab, bucketTop + up * 0.10f - right * 0.14f);
        var emptyBeaker = Pour(beaker, zWastePour, 0.09f, bucketTop + up * 0.06f - right * 0.03f, -115f, beakerLiquid, 0f, null, 0f);

        // ---------------------------------------------------------- meter display and buttons
        Vector3 lcdAt = K.Socket(meter, "Socket_Display");
        Vector3 lcdUp = (K.Socket(meter, "Socket_DisplayUp") - lcdAt).normalized;
        Vector3 lcdOut = (K.Socket(meter, "Socket_DisplayOut") - lcdAt).normalized;
        TextMeshPro lcd = K.Text("Display", meter.transform, lcdAt + lcdOut * 0.001f, Quaternion.LookRotation(-lcdOut, lcdUp),
            "pH --.--", new Vector2(0.12f, 0.045f), 0.2f);
        lcd.rectTransform.anchoredPosition = meter.transform.InverseTransformPoint(lcdAt + lcdOut * 0.001f);
        lcd.alignment = TextAlignmentOptions.Center;
        lcd.color = new Color(0.08f, 0.1f, 0.08f);
        var display = meter.AddComponent<MeterDisplay>();
        K.Set(display, "display", lcd);
        K.Set(display, "format", "pH {0:0.00}");
        K.Set(display, "settleSeconds", 1.8f);
        K.Set(display, "stableSuffix", "\n<size=55%>STABLE</size>");
        PushButtonPress Button(string child)
        {
            Transform cap = K.Child(meter, child);
            var press = cap.gameObject.AddComponent<PushButtonPress>();
            K.Set(press, "localPressDirection", cap.InverseTransformDirection(-lcdOut));
            K.Set(press, "travel", 0.003f);
            return press;
        }
        PushButtonPress cal = Button("PhMeter_CalButton"), read = Button("PhMeter_ReadButton");

        // Data sheet rows, hidden until recorded.
        Vector3 pageTop = sheet.transform.TransformDirection(K.B(Vector3.up)); // Blender +Y, the clip end
        TextMeshPro Row(string name, string socket, string value)
        {
            Vector3 at = K.Socket(sheet, socket) + up * 0.001f;
            var row = K.Text(name, sheet.transform, at, Quaternion.LookRotation(-up, pageTop), value, new Vector2(0.06f, 0.016f), 0.16f, false);
            row.rectTransform.anchoredPosition = sheet.transform.InverseTransformPoint(at);
            return row;
        }
        TextMeshPro rowPh = Row("Row_Ph", "Socket_Ph", "7.42"), rowTurbidity = Row("Row_Turbidity", "Socket_Turbidity", "38");

        // ---------------------------------------------------------- surprise
        // A fish hidden at the sample's surface inside the beaker. The Blender clip does everything; at rest the fish and
        // splash are shrunk to nothing, so the routine run shows nothing.
        Transform fish = kit.Pose("SurpriseFish", beaker.transform.position + up * (0.003f + 0.06f * 0.8f), upright, beaker.transform);
        SurpriseRig.Attach(fish.gameObject.AddComponent<SurpriseAnimation>(), ModelDir + "SurpriseFish.fbx", fish, new Transform[0]);

        void Handling(SequenceStep step, GrabbableObject part, bool enabled)
        {
            UnityEventTools.AddBoolPersistentListener(step.StepStartEvent, part.EnableGrab, enabled);
            UnityEventTools.AddBoolPersistentListener(step.StepStartEvent, part.EnableEquip, enabled);
        }

        // Wait for the container to be set down before allowing the next action.
        CompleteOnFunctionStep PourStep(string name, string title, string instruction, GameObject part, GrabbableObject grab,
            SnapZoneNew zone, PourAction pour)
        {
            var step = kit.Step<CompleteOnFunctionStep>(name, title, instruction, part);
            step.SequenceGrabbableObjects.Add(grab);
            var target = zone.GetComponent<BoxCollider>();
            target.center = new Vector3(-0.07f, -0.02f, 0f);
            target.size = new Vector3(0.24f, 0.24f, 0.15f);
            zone.SnapZoneActive = true;
            zone.gameObject.SetActive(false);
            K.SetActive(step.StepStartEvent, zone.gameObject, true);
            K.SetActive(step.StepCompleteEvent, zone.gameObject, false);
            Handling(step, grab, true);
            UnityEventTools.AddBoolPersistentListener(K.OnSnap(zone), grab.EnableEquip, false);
            K.Call(pour.onPoured, step.CompleteStep);
            return step;
        }

        // ---------------------------------------------------------- steps
        var s01 = kit.WalkStep("01_WalkToBench", "Go to the Lab Bench", "Use WASD to walk to the bench. Move the mouse to look around.", meter);
        var s02 = kit.Step<TriggerEnterStep>("02_CollectSample", "Collect a Water Sample",
            "Hold the left mouse button to drag the bottle into the tank on the left. Scroll to adjust reach.", bottle);
        s02.transform.SetPositionAndRotation(tank.transform.position + up * 0.09f, kit.Rig.rotation);
        var dip = s02.gameObject.AddComponent<BoxCollider>();
        dip.isTrigger = true;
        dip.size = DipSize;
        dip.center = DipCenter;
        K.SetList(s02, "collidersToPutInTrigger", new Object[] { bottle.GetComponent<Collider>() });
        s02.SequenceGrabbableObjects = new List<GrabbableObject> { bottleGrab };

        var s03 = PourStep("03_PourSample", "Pour the Sample", "Drag the bottle over the empty beaker beside the tank. Let go when it snaps into place.",
            bottle, bottleGrab, zBottlePour, fillBeaker);
        var s04 = ProbeStep(kit, "04_RinseProbe", "Rinse the Probe",
            "Press E on the probe beside the meter, then E on the clear rinse beaker. You can also drag the probe.", probe, probeGrab, zRinse);
        var s05 = kit.SnapStep("05_CalibratePh7", "Calibrate in pH 7", "Put the probe in the yellow pH 7 buffer.", probe, probeGrab, zPh7);
        var s06 = kit.ClickStep("06_PressCal", "Press CAL", "Click the blue CAL button on the left side of the meter.", cal.gameObject, cal.Press);
        var s07 = ProbeStep(kit, "07_CalibratePh4", "Calibrate in pH 4", "Move the probe to the red pH 4 buffer to finish calibrating.",
            probe, probeGrab, zPh4);
        var s08 = kit.SnapStep("08_ProbeInSample", "Probe in the Sample", "Move the probe into the sample beaker beside the tank.", probe, probeGrab, zSample);
        var s09 = kit.ClickStep("09_ReadPh", "Read the pH", "Click the green READ button on the right side of the meter.", read.gameObject, read.Press);
        var s10 = kit.ClickStep("10_RecordPh", "Record the pH", "The meter reads pH 7.42. Click the data sheet on the right to record it.", sheet);
        var s11 = kit.SnapStep("11_ReturnProbe", "Return the Probe", "Return the probe to the stand on the right side of the meter.", probe, probeGrab, zRest);
        var s12 = kit.PoiStep("12_StandTube", "Stand the Turbidity Tube",
            "Drag the tube to the holder. Hold Q or E to turn it upright with the dark end down, then release.",
            tube, tubeGrab, zTube, kit.Bench(TubeViewFrom.x, TubeViewFrom.y, TubeViewFrom.z),
            kit.Bench(TubeViewAt.x, TubeViewAt.y, TubeViewAt.z), kit.Bench(TubePanel.x, TubePanel.y, TubePanel.z));
        var s13 = PourStep("13_FillTube", "Fill the Turbidity Tube",
            "Move the sample beaker above the open end of the tube. Drag it or use E to pick up and place it.", beaker, beakerGrab, zTubePour, fillTube);
        var s14 = kit.ClickStep("14_ReadDepth", "Read the Depth", "Click the tube to read the depth on its scale.", tube);
        var s15 = kit.ClickStep("15_RecordTurbidity", "Record the Turbidity", "The water level is 38 cm. Click the data sheet to record the depth.", sheet);
        var s16 = PourStep("16_DisposeSample", "Dispose of the Sample", "Move the sample beaker over the blue waste bucket to empty it.",
            beaker, beakerGrab, zWastePour, emptyBeaker);

        Handling(s01, beakerGrab, false);
        Handling(s01, probeGrab, false);
        UnityEventTools.AddBoolPersistentListener(s01.StepStartEvent, bottleGrab.EnableEquip, false);
        foreach (var step in new[] { s04, s07, s11 }) Handling(step, probeGrab, true);
        foreach (var button in new[] { cal, read })
            button.GetComponent<BoxCollider>().size = new Vector3(0.062f, 0.026f, 0.046f);
        UnityEventTools.AddStringPersistentListener(K.OnSnap(zPh7), display.ShowText, "pH 7.0\n<size=55%>BUFFER 7</size>");
        UnityEventTools.AddStringPersistentListener(K.Click(cal.gameObject, s06), display.ShowText, "pH 7.00\n<size=55%>CAL 1/2 OK</size>");
        UnityEventTools.AddStringPersistentListener(K.OnSnap(zPh4), display.ShowText, "pH 4.00\n<size=55%>CAL 2/2 OK</size>");
        UnityEventTools.AddStringPersistentListener(K.OnSnap(zSample), display.ShowText, "pH --.--");
        UnityEventTools.AddFloatPersistentListener(K.Click(read.gameObject, s09), display.SettleTo, 7.42f);
        K.SetActive(K.Click(sheet, s10), rowPh.gameObject, true);
        K.SetActive(K.Click(sheet, s15), rowTurbidity.gameObject, true);

        kit.ConfigurePoi((tube, lying));
        kit.FinishSteps(s01, s02, s03, s04, s05, s06, s07, s08, s09, s10, s11, s12, s13, s14, s15, s16);
    }

    /// <summary>A snap step for the probe, which can be picked up again for the next beaker.</summary>
    private static SnapObjectToZoneStep ProbeStep(K kit, string name, string title, string instruction, GameObject probe,
        GrabbableObject grab, SnapZoneNew zone)
    {
        var step = kit.SnapStep(name, title, instruction, probe, grab, zone);
        K.Set(step, "disableCanGrabOnSnap", false);
        K.Set(step, "disableCanEquipOnSnap", false);
        return step;
    }

    private static GameObject Fixed(K kit, string model, Vector3 at, string label = null)
    {
        GameObject go = kit.Prop(model, model, at, label: label);
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        return go;
    }
}
