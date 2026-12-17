using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Builds Assets/Scenes/BloodPressure.unity with LabSceneKit: an exam table with a seated training mannequin and the
/// BP kit (models from Assets/Models/BloodPressure), and 15 steps. Menu: Tools > Labs > Build Blood Pressure.
/// Runtime pieces: CuffPressure (the only lab script: gauge fall, heartbeat taps, gated systolic/diastolic clicks),
/// GaugeNeedle, StepClickTarget, HingeController, PoiAlignedSnap, PourAction (as a mover), SurpriseAnimation + SurpriseRig.
/// </summary>
public static class BloodPressureSceneBuilder
{
    private const string Models = "Assets/Models/BloodPressure/";

    // Station frame (Blender metres: origin on the floor at the table centre, x right, y away, z up).
    private const float TableTop = 0.74f;
    private static readonly Vector3 PillowAt = new(-0.25f, -0.20f, TableTop);
    private static readonly Vector3 CuffAt = new(-0.53f, -0.20f, 0.92f);
    private static readonly Vector3 BellAt = new(-0.355f, -0.20f, 0.959f);
    private static readonly Vector3 GaugeAt = new(0.02f, 0.05f, TableTop);
    private static readonly Vector3 BulbAt = new(0.12f, -0.10f, TableTop);
    private static readonly Vector3 CuffStart = new(0.28f, -0.20f, TableTop + 0.062f);
    private const float ArmDownDegrees = 50f;

    [MenuItem("Tools/Labs/Build Blood Pressure")]
    public static void Build() => LabSceneKit.Build(new LabSceneKit.Spec
    {
        sceneName = "BloodPressure",
        displayName = "Blood Pressure",
        root = "Assets/BloodPressure",
        modelDirs = new[] { Models },
        triggerStepName = "09_PumpCuff",
        surpriseTargetName = "Cuff",
    }, BuildLab);

    private static void BuildLab(LabSceneKit kit)
    {
        kit.RemapAtlas("BloodPressure");
        kit.PlaceBench(0.9f, 0f, TableTop, standDistance: 4.8f, clearMargin: 1.8f); // the exam table is part of the model
        Vector3 S(Vector3 b) => kit.P(b.x, b.z, b.y);
        Quaternion rot = kit.KitRotation;
        kit.PanelAt = kit.P(-0.15f, 1.55f, 0.25f);

        // ---------------------------------------------------------------- table, chair, mannequin
        GameObject station = kit.Prop("ExamStation", "ExamStation", S(Vector3.zero), collider: false);
        var top = new GameObject("TableTopCollider");
        top.transform.SetParent(station.transform, false);
        top.transform.SetPositionAndRotation(kit.P(0f, TableTop - 0.015f, 0f), kit.Rig.rotation);
        top.AddComponent<BoxCollider>().size = new Vector3(0.9f, 0.03f, 0.6f);
        Material sideMat = kit.MakeMaterial("M_BloodPressure_SideTable", new Color(0.55f, 0.57f, 0.6f), 0.1f, 0.3f);
        kit.Block("SideTable", kit.Rig, kit.P(0.78f, TableTop / 2f, 0f), new Vector3(0.5f, TableTop, 0.5f), sideMat);

        // Right arm starts down by the patient's side; the click swings it up onto the pillow.
        Transform arm = LabSceneKit.Child(station, "ExamStation_RightArm");
        Vector3 armAxis = -LabSceneKit.BLocalDir(station, arm, Vector3.up); // Blender +Y turn = the opposite Unity axis
        arm.localRotation *= Quaternion.AngleAxis(ArmDownDegrees, armAxis);
        HingeController armHinge = LabSceneKit.Hinge(arm.gameObject, arm, armAxis, -ArmDownDegrees, 60f);

        // ---------------------------------------------------------------- gauge, bulb, tubing, stethoscope, chart
        GameObject gauge = kit.Prop("BPGauge", "BPGauge", S(GaugeAt), label: "Pressure gauge");
        Transform needleT = LabSceneKit.Child(gauge, "BPGauge_Needle");
        var needle = needleT.gameObject.AddComponent<GaugeNeedle>();
        LabSceneKit.Set(needle, "localAxis", LabSceneKit.BLocalDir(gauge, needleT, Vector3.down)); // out of the dial face
        LabSceneKit.Set(needle, "degreesPerUnit", 1f);   // 300 mmHg over 300 degrees, clockwise
        LabSceneKit.Set(needle, "maxValue", 300f);
        LabSceneKit.Set(needle, "response", 8f);

        GameObject bulb = kit.Prop("InflationBulb", "InflationBulb", S(BulbAt), collider: false, label: "Inflation bulb");
        Transform bladder = LabSceneKit.Child(bulb, "InflationBulb_Bladder");
        Transform valve = LabSceneKit.Child(bulb, "InflationBulb_Valve");
        HingeController valveHinge = LabSceneKit.Hinge(valve.gameObject, valve, LabSceneKit.BLocalDir(bulb, valve, Vector3.forward), 180f, 360f);
        var cuffPressure = bulb.AddComponent<CuffPressure>();
        LabSceneKit.Set(cuffPressure, "needle", needle);
        LabSceneKit.Set(cuffPressure, "bladder", bladder);

        GameObject tubing = kit.Prop("CuffTubing", "CuffTubing", S(Vector3.zero), collider: false);
        tubing.SetActive(false);
        GameObject headset = kit.Prop("StethoscopeHeadset", "StethoscopeHeadset", S(new Vector3(0.70f, -0.12f, TableTop)), label: "Stethoscope");

        GameObject chart = kit.Prop("Assets/Models/LabShared/LabNotebook.fbx", "PatientChart", S(new Vector3(-0.25f, 0.13f, TableTop + 0.0005f)), label: "Patient chart");
        Transform cover = LabSceneKit.Child(chart, "LabNotebook_Cover");
        HingeController coverHinge = LabSceneKit.Hinge(chart, cover, -LabSceneKit.BLocalDir(chart, cover, Vector3.up), -180f);
        Quaternion pageRot = Quaternion.LookRotation(-kit.Up, kit.Fwd);
        TextMeshPro Row(string name, float y, string body, bool active) => LabSceneKit.Text(name, chart.transform,
            LabSceneKit.BPoint(chart, new Vector3(0f, y, 0.0108f)), pageRot, body, new Vector2(0.15f, 0.012f), 0.12f, active);
        Row("Row_Patient", 0.075f, "Patient: A. Rivera   Age 34", true);
        Row("Row_Reason", 0.060f, "Routine check, right arm", true);
        TextMeshPro rowBp = Row("Row_BP", 0.040f, "BP 120 / 80 mmHg", false);

        // ---------------------------------------------------------------- loose parts
        GameObject pillow = kit.Part("ArmPillow", "ArmPillow", "Arm pillow", kit.P(0.78f, TableTop, 0.10f), out var pillowGrab);
        SnapZoneNew pillowZone = kit.Zone("Zone_Pillow", pillow, pillowGrab, S(PillowAt));
        GameObject bell = kit.Part("StethoscopeBell", "StethoscopeBell", "Stethoscope bell", kit.P(0.88f, TableTop, -0.15f), out var bellGrab);
        SnapZoneNew bellZone = kit.Zone("Zone_Bell", bell, bellGrab, S(BellAt));

        // The cuff is the surprise target: an empty "Cuff" with the Blender clip's rig under it, made grabbable.
        var cuff = new GameObject("Cuff");
        cuff.transform.SetParent(kit.Rig, false);
        cuff.transform.SetPositionAndRotation(S(CuffStart), rot);
        var surprise = cuff.AddComponent<SurpriseAnimation>();
        SurpriseRig.Attach(surprise, Models + "Cuff.fbx", cuff.transform, new Transform[0]);
        LabSceneKit.FitBox(cuff, cuff.AddComponent<BoxCollider>(), 1f);
        var cuffRb = cuff.AddComponent<Rigidbody>();
        cuffRb.mass = 0.3f;
        var cuffGrab = cuff.AddComponent<GrabbableObject>();
        cuffGrab.objectName = "BP cuff";
        cuffGrab.canGrab = cuffGrab.canEquip = cuffGrab.canSnap = true;
        cuffGrab.inSnapPosition = false;
        cuffGrab.rb = cuffRb;
        EditorUtility.SetDirty(cuffGrab);
        SnapZoneNew cuffZone = kit.Zone("Zone_Cuff", cuff, cuffGrab, S(CuffAt));
        LabSceneKit.SetActive(LabSceneKit.OnSnap(cuffZone), tubing, true);
        Transform cuffBack = kit.Pose("Cuff_BackOnTable", S(CuffStart), rot);
        PourAction removeCuff = LabSceneKit.Pour(cuff, null, cuffBack, null, 0f, null, 0f, pourSeconds: 0.01f, moveSeconds: 0.8f);

        // ---------------------------------------------------------------- steps
        var s01 = kit.WalkStep("01_WalkToPatient", "Go to the Patient", "Walk up to the exam table.", station);
        var s02 = kit.ClickStep("02_ReadChart", "Check the Chart", "Click the patient's chart to open it and check who you are seeing.",
            chart, coverHinge.ToggleHinges);
        var s03 = kit.SnapStep("03_PlacePillow", "Set Out the Pillow",
            "Pick up the arm pillow from the side table and put it on the exam table in front of the patient's right arm.",
            pillow, pillowGrab, pillowZone);
        var s04 = kit.ClickStep("04_RestArm", "Rest the Arm", "Click the patient's right arm to rest it on the pillow, at heart level.",
            arm.gameObject, armHinge.ToggleHinges);
        Quaternion poiGrab = Quaternion.AngleAxis(90f, kit.Fwd) * rot;
        var s05 = kit.PoiStep("05_WrapCuff", "Wrap the Cuff",
            "Close-up view. Drag the cuff onto the upper arm, above the elbow. Press Q or E to turn it so it runs along " +
            "the arm, then let go to wrap it on.", cuff, cuffGrab, cuffZone,
            kit.P(-0.12f, 1.02f, -1.12f), kit.P(-0.12f, 0.88f, -0.20f), kit.P(-0.20f, 1.30f, 0.05f));
        LabSceneKit.SetList(kit.Poi, "collidersToDisableOnGrab",
            new Object[] { arm.GetComponent<Collider>(), pillow.GetComponent<Collider>() });
        var s06 = kit.ClickStep("06_CloseValve", "Close the Valve", "Click the screw valve on the bulb to close it.",
            valve.gameObject, valveHinge.ToggleHinges);
        var s07 = kit.ClickStep("07_PutOnStethoscope", "Put On the Stethoscope", "Click the stethoscope to put the earpieces in.", headset);
        LabSceneKit.SetActive(LabSceneKit.Click(headset, s07), headset, false);
        var s08 = kit.SnapStep("08_PlaceBell", "Place the Stethoscope Bell",
            "Pick up the stethoscope bell and place it on the inside of the elbow, just below the cuff.", bell, bellGrab, bellZone);
        var s09 = kit.ClickStep("09_PumpCuff", "Pump Up the Cuff", "Click the bulb to pump the cuff up to 160 mmHg.",
            bladder.gameObject, cuffPressure.Pump);
        var s10 = kit.ClickStep("10_OpenValve", "Open the Valve Slowly",
            "Click the valve to open it a little, so the pressure falls slowly.", valve.gameObject, valveHinge.ToggleHinges, cuffPressure.OpenSlowly);
        var s11 = kit.Step<CompleteOnFunctionStep>("11_NoteSystolic", "Note the Systolic Pressure",
            "Listen as the needle falls. Click the gauge when you hear the first tapping sound.", gauge);
        LabSceneKit.Call(LabSceneKit.Click(gauge, s11), cuffPressure.NoteSystolic);
        LabSceneKit.Call(cuffPressure.onSystolicNoted, s11.CompleteStep);
        var s12 = kit.Step<CompleteOnFunctionStep>("12_NoteDiastolic", "Note the Diastolic Pressure",
            "Keep listening. Click the gauge when the tapping stops.", gauge);
        LabSceneKit.Call(LabSceneKit.Click(gauge, s12), cuffPressure.NoteDiastolic);
        LabSceneKit.Call(cuffPressure.onDiastolicNoted, s12.CompleteStep);
        var s13 = kit.ClickStep("13_DeflateCuff", "Deflate the Cuff", "Click the valve to open it fully and let the rest of the air out.",
            valve.gameObject, cuffPressure.Deflate);
        var s14 = kit.ClickStep("14_RemoveCuff", "Remove the Cuff", "Click the cuff to take it off the arm.", cuff, removeCuff.Pour);
        LabSceneKit.SetActive(LabSceneKit.Click(cuff, s14), tubing, false);
        var s15 = kit.ClickStep("15_RecordReading", "Record the Reading", "Click the chart to write down the blood pressure.", chart);
        LabSceneKit.SetActive(LabSceneKit.Click(chart, s15), rowBp.gameObject, true);

        // The valve screw and bulb are small: give their click boxes some slack.
        foreach (Transform t in new[] { valve, bladder })
            if (t.TryGetComponent(out BoxCollider box)) box.size *= 2f;

        kit.ConfigurePoi((cuff, poiGrab));
        kit.FinishSteps(s01, s02, s03, s04, s05, s06, s07, s08, s09, s10, s11, s12, s13, s14, s15);
        kit.Log($"station {station.transform.position}, cuff zone {cuffZone.transform.position}, bell zone {bellZone.transform.position}");
    }
}
