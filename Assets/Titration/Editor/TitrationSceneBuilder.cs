using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using K = LabSceneKit;

/// <summary>
/// Builds Assets/Scenes/Titration.unity (lab 4, acid-base titration) with LabSceneKit. Models come from
/// Assets/Models/Titration; the clamp stand and notebook are the shared ones (Assets/Models/LabShared).
/// Menu: Tools > Labs > Build Titration. Safe to run again (it rebuilds from MttAssay). See Assets/Titration/README.md.
/// No lab-specific runtime scripts: pours and drains are PourAction, the stopcock, switch and notebook cover are
/// HingeController, the stir bar is SpinController, colour changes are SetActive swaps.
/// </summary>
public static class TitrationSceneBuilder
{
    private const string Models = "Assets/Models/Titration/";
    private const string Shared = "Assets/Models/LabShared/"; // shared models

    // Burette (Blender, origin at the tip): 0.00 mL at 0.470 m, 8 mm per mL, liquid column 0.050..0.470.
    private const float StartReading = 0.50f, EndReading = 24.80f;
    private static float BuretteLevel(float mL) => (0.470f - 0.008f * mL - 0.050f) / 0.420f;
    private const float FlaskAcidLevel = 0.28f, FlaskEndLevel = 0.56f; // flask liquid scale (25 mL, about 49 mL)
    private const float ClampHeight = 0.595f; // burette clamp on the rod, above the bench
    private const float GripAboveTip = 0.40f; // Burette/Socket_Grip

    [MenuItem("Tools/Labs/Build Titration")]
    public static void Build() => K.Build(new K.Spec
    {
        sceneName = "Titration",
        displayName = "Acid-Base Titration",
        root = "Assets/Titration",
        modelDirs = new[] { Models },
        triggerStepName = "11_StirrerOn",
        surpriseTargetName = "StirBar",
    }, Lab);

    private static void Lab(K kit)
    {
        kit.RemapAtlas("Titration");
        kit.PlaceBench(1.6f, 0.75f);
        Vector3 up = kit.Up, fwd = kit.Fwd, right = kit.Right;
        Quaternion q = kit.KitRotation;
        float benchY = kit.Bench(0f, 0f).y;

        Material acid = kit.MakeMaterial("M_Titration_Clear", new Color(0.86f, 0.93f, 1f, 0.5f), 0f, 0.9f, true);
        Material pink = kit.MakeMaterial("M_Titration_Pink", new Color(1f, 0.66f, 0.82f, 0.6f), 0f, 0.9f, true);
        Material led = kit.MakeMaterial("M_Titration_LedOn", new Color(0.2f, 1f, 0.3f), 0f, 0.8f, false, new Color(0.3f, 2.5f, 0.5f));

        // ---------------------------------------------------------------- stand, clamp, stirrer
        GameObject stand = kit.Prop(Shared + "ClampStand.fbx", "ClampStand", kit.Bench(0f, 0.22f), collider: false, label: "Clamp stand");
        var standBox = stand.AddComponent<BoxCollider>(); // only the base, so the rod never blocks a click
        standBox.center = K.B(new Vector3(0f, -0.07f, 0.008f));
        standBox.size = Abs(K.B(new Vector3(0.13f, 0.21f, 0.016f)));
        GameObject clamp = kit.Prop("BuretteClamp", "BuretteClamp", K.BPoint(stand, new Vector3(0f, 0f, ClampHeight)));
        Vector3 axisAtClamp = K.Socket(clamp, "Socket_Burette");
        Vector3 buretteHome = axisAtClamp - up * GripAboveTip;
        Vector3 axisOnBench = axisAtClamp - up * (axisAtClamp.y - benchY);
        // The stirrer stands on the stand's base plate (15 mm), under the burette.
        GameObject stirrer = kit.Prop("MagneticStirrer", "MagneticStirrer", axisOnBench + up * 0.015f, collider: false, label: "Magnetic stirrer");
        Vector3 plate = K.Socket(stirrer, "Socket_Plate");

        // ---------------------------------------------------------------- burette
        GameObject burette = kit.Part("Burette", "Burette", "Burette", kit.Bench(0.12f, -0.26f), out GrabbableObject buretteGrab,
            K.AlignRotation(Vector3.forward, right, Vector3.down, up)); // lying, tip on the left, scale facing up
        var bBox = burette.GetComponent<BoxCollider>(); // the tube only, so the stopcock can be clicked on its own
        bBox.center = K.B(new Vector3(0.004f, 0f, 0.275f));
        bBox.size = Abs(K.B(new Vector3(0.03f, 0.02f, 0.45f)));
        SnapZoneNew buretteZone = kit.Zone("Zone_Burette", burette, buretteGrab, buretteHome);
        Transform buretteLiquid = K.Child(burette, "Burette_Liquid");
        K.SetMaterial(burette, "Burette_Liquid", acid);
        PourAction.SetLevel(buretteLiquid, 0f);
        Transform stopcock = K.Child(burette, "Burette_Stopcock");
        HingeController stopcockTurn = K.Hinge(stopcock.gameObject, stopcock, K.BLocalDir(burette, stopcock, Vector3.right), 90f, 360f);
        Vector3 tip = buretteHome;   // world position of the tip once clamped
        Vector3 top = buretteHome + up * 0.50f;

        // ---------------------------------------------------------------- funnel and its beaker
        GameObject funnelBeaker = kit.Prop("FunnelBeaker", "FunnelBeaker", kit.Bench(0.34f, 0.02f), label: "Funnel beaker");
        GameObject funnel = kit.Part("Funnel", "Funnel", "Funnel", kit.Bench(0.22f, 0.04f), out GrabbableObject funnelGrab);
        Vector3 funnelInBurette = top - up * 0.03f;
        SnapZoneNew funnelZone = kit.Zone("Zone_FunnelInBurette", funnel, funnelGrab, funnelInBurette);
        SnapZoneNew funnelRestZone = kit.Zone("Zone_FunnelBeaker", funnel, funnelGrab, K.Socket(funnelBeaker, "Socket_Funnel"));

        // ---------------------------------------------------------------- NaOH bottle: one pour into the funnel
        GameObject bottle = kit.Prop("NaOHBottle", "NaOHBottle", kit.Bench(0.52f, 0.16f), label: "NaOH");
        Quaternion tilt = Quaternion.AngleAxis(110f, fwd);        // mouth turns toward the funnel, on its left
        Vector3 mouthAt = funnelInBurette + up * 0.095f + right * 0.012f;
        Vector3 bottleAt = mouthAt - tilt * up * 0.188f;
        Transform bottlePour = kit.Pose("NaOH_PourPose", bottleAt, tilt * q);
        Transform bottleRest = kit.Pose("NaOH_RestPose", bottle.transform.position, bottle.transform.rotation);
        GameObject naohStream = Stream(kit, "NaOH_Stream", mouthAt, funnelInBurette + up * 0.06f, acid);
        PourAction fill = K.Pour(bottle, bottlePour, bottleRest, null, 0f, buretteLiquid, BuretteLevel(StartReading), naohStream, 2.0f);

        // ---------------------------------------------------------------- flask, pipette, indicator, stir bar
        GameObject flask = kit.Part("ConicalFlask", "ConicalFlask", "Conical flask", kit.Bench(-0.26f, 0f), out GrabbableObject flaskGrab);
        Transform flaskLiquid = K.Child(flask, "ConicalFlask_Liquid");
        K.SetMaterial(flask, "ConicalFlask_Liquid", acid);
        PourAction.SetLevel(flaskLiquid, 0f);
        // The endpoint colour is a copy of the liquid at its final level, swapped in when the drain ends.
        GameObject flaskPink = Object.Instantiate(flaskLiquid.gameObject, flaskLiquid.parent);
        flaskPink.name = "ConicalFlask_LiquidPink";
        flaskPink.GetComponent<Renderer>().sharedMaterial = pink;
        PourAction.SetLevel(flaskPink.transform, FlaskEndLevel);
        flaskPink.SetActive(false);
        SnapZoneNew flaskZone = kit.Zone("Zone_FlaskOnStirrer", flask, flaskGrab, plate);

        // Pipette: a close-up. It lies on the bench on the flask's line and is fitted upright over the flask mouth.
        Quaternion inPlane90 = Quaternion.AngleAxis(90f, fwd);
        GameObject pipette = kit.Part("VolumetricPipette", "VolumetricPipette", "25 mL pipette", kit.Bench(-0.70f, 0f),
            out GrabbableObject pipetteGrab, inPlane90 * q);
        Vector3 flaskMouth = K.Socket(flask, "Socket_Mouth");
        SnapZoneNew pipetteZone = kit.Zone("Zone_PipetteOverFlask", pipette, pipetteGrab, flaskMouth - up * 0.03f);
        Transform pipetteRest = kit.Pose("Pipette_RestPose", kit.Bench(-0.62f, -0.18f, 0.006f), inPlane90 * q);
        PourAction dispense = K.Pour(pipette, null, pipetteRest, null, 0f, flaskLiquid, FlaskAcidLevel, null, 1.5f);
        UnityEventTools.AddPersistentListener(K.OnSnap(pipetteZone), dispense.Pour);

        GameObject indicator = kit.Prop("IndicatorBottle", "IndicatorBottle", kit.Bench(-0.08f, -0.12f), label: "Phenolphthalein");
        Quaternion dropTilt = Quaternion.AngleAxis(150f, fwd); // tip turns down and left, toward the flask
        Vector3 dropAt = flaskMouth + up * 0.03f;
        Transform indicatorPour = kit.Pose("Indicator_PourPose", dropAt - dropTilt * up * 0.094f, dropTilt * q);
        Transform indicatorRest = kit.Pose("Indicator_RestPose", indicator.transform.position, indicator.transform.rotation);
        PourAction drops = K.Pour(indicator, indicatorPour, indicatorRest, null, 0f, null, 0f, null, 1.0f);

        // Stir bar: the surprise target. Its mesh comes in with the Blender clip (SurpriseRig).
        var stirBar = new GameObject("StirBar");
        stirBar.transform.SetParent(kit.Rig, false);
        stirBar.transform.SetPositionAndRotation(kit.Bench(-0.10f, -0.26f, 0.004f), q);
        var surprise = stirBar.AddComponent<SurpriseAnimation>();
        SurpriseRig.Attach(surprise, Models + "StirBar.fbx", stirBar.transform, new Transform[0]);
        K.FitBox(stirBar, stirBar.AddComponent<BoxCollider>(), 1.2f);
        var sbBody = stirBar.AddComponent<Rigidbody>();
        sbBody.mass = 0.02f;
        var stirGrab = stirBar.AddComponent<GrabbableObject>();
        stirGrab.objectName = "Stir bar";
        stirGrab.canGrab = stirGrab.canEquip = stirGrab.canSnap = true;
        stirGrab.rb = sbBody;
        var spin = stirBar.AddComponent<SpinController>();
        spin.spinAxis = SpinController.SpinAxis.Y; // the model's local Y is Blender Z, straight up
        spin.speed = 540f;
        // Snapped in the flask once the flask is on the stirrer, resting on the flask floor.
        Vector3 flaskFloorOnStirrer = plate + up * 0.003f;
        SnapZoneNew stirZone = kit.Zone("Zone_StirBarInFlask", stirBar, stirGrab, flaskFloorOnStirrer + up * 0.004f);

        // Stirrer switch and power light.
        Transform rocker = K.Child(stirrer, "MagneticStirrer_Switch");
        HingeController rockerTurn = K.Hinge(rocker.gameObject, rocker, K.BLocalDir(stirrer, rocker, Vector3.right), 14f, 200f);
        Transform ledSpot = K.Child(stirrer, "MagneticStirrer_Led");
        GameObject ledOn = kit.Block("Led_On", ledSpot, ledSpot.position - fwd * 0.003f, Vector3.one * 0.0068f, led,
            type: PrimitiveType.Sphere, collider: false);
        ledOn.SetActive(false);

        // Titration: the burette drains into the flask while the stopcock is open.
        GameObject drip = Stream(kit, "Burette_Drip", tip, plate + up * 0.02f, acid, 0.0018f);
        PourAction drain = K.Pour(burette, null, null, buretteLiquid, BuretteLevel(EndReading), flaskLiquid, FlaskEndLevel, drip, 4.5f);
        UnityEventTools.AddBoolPersistentListener(drain.onPoured, flaskLiquid.gameObject.SetActive, false);
        UnityEventTools.AddBoolPersistentListener(drain.onPoured, flaskPink.SetActive, true);

        // Notebook (shared model), front left, with the three rows written by the last step.
        GameObject notebook = kit.Prop(Shared + "LabNotebook.fbx", "LabNotebook", kit.Bench(-0.50f, -0.24f, 0.0005f), label: "Lab notebook");
        Transform cover = K.Child(notebook, "LabNotebook_Cover");
        HingeController coverTurn = K.Hinge(notebook, cover, -K.BLocalDir(notebook, cover, Vector3.up), -180f, 225f);
        Quaternion page = Quaternion.LookRotation(-up, K.BDir(notebook, Vector3.up));
        string[] rows =
        {
            $"Start   {StartReading:0.00} mL",
            $"Final   {EndReading:0.00} mL",
            $"NaOH used   {EndReading - StartReading:0.00} mL",
        };
        var rowObjects = new GameObject[rows.Length];
        for (int i = 0; i < rows.Length; i++)
            rowObjects[i] = K.Text($"Notebook_Row{i + 1}", notebook.transform, K.BPoint(notebook, new Vector3(0f, 0.060f - 0.015f * i, 0.0108f)),
                page, rows[i], new Vector2(0.15f, 0.012f), active: false).gameObject;

        // ---------------------------------------------------------------- steps
        var s01 = kit.WalkStep("01_WalkToBench", "Go to the Lab Bench", "Walk up to the lab bench.", stand);
        var s02 = kit.SnapStep("02_ClampBurette", "Clamp the Burette",
            "Pick up the burette and put it in the clamp on the stand, stopcock at the bottom.", burette, buretteGrab, buretteZone);
        var s03 = kit.SnapStep("03_InsertFunnel", "Put In the Funnel",
            "Put the funnel in the top of the burette.", funnel, funnelGrab, funnelZone);
        K.Set(s03, "disableCanGrabOnSnap", false); // it comes out again in step 5
        var s04 = kit.Step<CompleteOnFunctionStep>("04_FillBurette", "Fill the Burette",
            "Click the NaOH bottle to fill the burette through the funnel, to just below the 0 mark.", bottle);
        var s05 = kit.SnapStep("05_RemoveFunnel", "Remove the Funnel",
            "Take the funnel out of the burette and set it in its beaker.", funnel, funnelGrab, funnelRestZone);
        var s06 = kit.ClickStep("06_ReadStartVolume", "Read the Starting Volume",
            "Click the burette to read the starting volume at the bottom of the meniscus.", burette);
        var s07 = kit.PoiStep("07_PipetteAcid", "Pipette the Acid",
            "Close-up view. Drag the 25 mL pipette over the flask with the left mouse button. Press Q or E to turn it " +
            "upright, then let go to run 25 mL of HCl into the flask.",
            pipette, pipetteGrab, pipetteZone,
            kit.Bench(-0.40f, -0.75f, 0.30f), kit.Bench(-0.45f, 0f, 0.18f), kit.Bench(-0.70f, -0.10f, 0.55f));
        var s08 = kit.ClickStep("08_AddIndicator", "Add the Indicator",
            "Click the phenolphthalein bottle to add two drops to the flask.", indicator, drops.Pour);
        var s09 = kit.SnapStep("09_FlaskOnStirrer", "Put the Flask on the Stirrer",
            "Put the flask on the stirrer, under the burette tip.", flask, flaskGrab, flaskZone);
        var s10 = kit.SnapStep("10_AddStirBar", "Add the Stir Bar",
            "Drop the stir bar into the flask.", stirBar, stirGrab, stirZone);
        var s11 = kit.ClickStep("11_StirrerOn", "Switch On the Stirrer",
            "Click the stirrer's power switch to start stirring.", rocker.gameObject,
            rockerTurn.ToggleHinges, spin.StartSpinning);
        K.SetActive(K.Click(rocker.gameObject, s11), ledOn, true);
        var s12 = kit.ClickStep("12_OpenStopcock", "Open the Stopcock",
            "Click the stopcock to let NaOH drip into the flask.", stopcock.gameObject,
            stopcockTurn.ToggleHinges, drain.Pour);
        var stopcockCollider = stopcock.GetComponent<Collider>();
        K.SetEnabled(K.Click(stopcock.gameObject, s12), stopcockCollider, false); // closing waits for the endpoint
        K.SetEnabled(drain.onPoured, stopcockCollider, true);
        var s13 = kit.ClickStep("13_CloseStopcock", "Close at the Endpoint",
            "Watch the flask. When a faint pink colour stays, click the stopcock to close it.", stopcock.gameObject,
            stopcockTurn.ToggleHinges);
        var s14 = kit.ClickStep("14_ReadFinalVolume", "Read the Final Volume",
            "Click the burette to read the final volume.", burette);
        var s15 = kit.ClickStep("15_RecordResult", "Record the Volumes",
            "Click the notebook to write down the start and final volumes.", notebook, coverTurn.ToggleHinges);
        foreach (GameObject row in rowObjects) K.SetActive(K.Click(notebook, s15), row, true);

        // Fill: the step ends when the pour does; the bottle can't be clicked twice.
        WireFill(kit, bottle, s04, fill);

        kit.ConfigurePoi((pipette, inPlane90 * q));
        kit.FinishSteps(s01, s02, s03, s04, s05, s06, s07, s08, s09, s10, s11, s12, s13, s14, s15);
        kit.Log($"burette home {buretteHome}, tip {tip}, plate {plate}, flask mouth {flaskMouth}");
    }

    private static void WireFill(K kit, GameObject bottle, SequenceStep step, PourAction fill)
    {
        var click = K.Click(bottle, step);
        K.Call(click, fill.Pour);
        K.SetEnabled(click, bottle.GetComponent<Collider>(), false);
        UnityEventTools.AddPersistentListener(fill.onPoured, step.CompleteStep);
    }

    /// <summary>A thin liquid stream (cylinder) from a to b, hidden until its pour shows it.</summary>
    private static GameObject Stream(K kit, string name, Vector3 a, Vector3 b, Material mat, float radius = 0.0025f)
    {
        Vector3 d = b - a;
        GameObject s = kit.Block(name, kit.Rig, (a + b) / 2f, new Vector3(radius * 2f, d.magnitude / 2f, radius * 2f), mat,
            Quaternion.FromToRotation(Vector3.up, d.normalized), PrimitiveType.Cylinder, collider: false);
        s.SetActive(false);
        return s;
    }

    private static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
}
