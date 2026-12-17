using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Builds Assets/Scenes/OhmsLaw.unity with LabSceneKit: a bench with the Ohm's law kit (models from
/// Assets/Models/OhmsLaw) and 15 steps. Menu: Tools > Labs > Build Ohm's Law. Safe to run again.
/// No lab-specific runtime code: StepClickTarget, HingeController, MeterDisplay, PourAction (as a mover),
/// PoiAlignedSnap, SurpriseAnimation + SurpriseRig, and SetActive bindings do everything.
/// </summary>
public static class OhmsLawSceneBuilder
{
    private const string Models = "Assets/Models/OhmsLaw/";
    private const string Root = "Assets/OhmsLaw";

    // Station frame (Blender metres: x right, y away from the player, z up from the bench top).
    private static readonly Vector3 SupplyAt = new(-0.42f, 0.12f, 0f);
    private static readonly Vector3 BoardAt = new(0f, -0.08f, 0f);
    private static readonly Vector3 ResistorAt = new(-0.04f, -0.06f, 0.015f);
    private static readonly Vector3 BulbBlockAt = new(0.08f, -0.06f, 0.015f);
    private static readonly Vector3 RedSocket = new(-0.12f, -0.12f, 0.015f);
    private static readonly Vector3 BlackSocket = new(0.12f, -0.12f, 0.015f);
    private static readonly Vector3 ProbesVAt = new(-0.04f, -0.06f, 0.025f);  // tips in the resistor carrier's top sockets
    private static readonly Vector3 ProbesAAt = new(0.04f, -0.12f, 0.015f);   // tips in the board's two A sockets
    private static readonly Vector3 MeterAt = new(0.40f, 0.02f, 0f);
    // Bulb close-up camera: high and near, looking down past the leads that lie along the bench front (from the
    // old view, 0.95 m out and 0.30 m up, the black lead's cable sat between the camera and the bulb holder).
    public static readonly Vector3 BulbViewFrom = new(0.16f, -0.55f, 0.55f);
    public static readonly Vector3 BulbViewAt = new(0.16f, -0.04f, 0.02f);

    [MenuItem("Tools/Labs/Build Ohm's Law")]
    public static void Build() => LabSceneKit.Build(new LabSceneKit.Spec
    {
        sceneName = "OhmsLaw",
        displayName = "Ohm's Law",
        root = Root,
        modelDirs = new[] { Models },
        triggerStepName = "07_PowerOn",
        surpriseTargetName = "BulbGlass",
    }, BuildLab);

    private static void BuildLab(LabSceneKit kit)
    {
        kit.RemapAtlas("OhmsLaw");
        kit.PlaceBench(1.6f, 0.7f);
        Vector3 S(Vector3 b) => kit.Bench(b.x, b.y, b.z);
        Quaternion rot = kit.KitRotation;

        // ---------------------------------------------------------------- props that stay put
        GameObject supply = kit.Prop("PowerSupply", "PowerSupply", S(SupplyAt), collider: false, label: "Power supply");
        GameObject board = kit.Prop("CircuitBoard", "CircuitBoard", S(BoardAt), label: "Circuit board");
        GameObject meter = kit.Prop("Multimeter", "Multimeter", S(MeterAt), collider: false, label: "Multimeter");
        GameObject book = kit.Prop("Assets/Models/LabShared/LabNotebook.fbx", "Worksheet", S(new Vector3(-0.63f, -0.02f, 0.0005f)), label: "Worksheet");

        // Supply: rocker switch and the voltage readout (blank while off).
        Transform rocker = LabSceneKit.Child(supply, "PowerSupply_Switch");
        HingeController rockerHinge = LabSceneKit.Hinge(rocker.gameObject, rocker,
            LabSceneKit.BLocalDir(supply, rocker, Vector3.right), 16f);
        TextMeshPro supplyText = LabSceneKit.Text("SupplyDisplay", supply.transform,
            LabSceneKit.Socket(supply, "Socket_Display") - kit.Fwd * 0.001f, Quaternion.LookRotation(kit.Fwd, kit.Up), "",
            new Vector2(0.09f, 0.032f), 0.3f);
        supplyText.color = new Color(0.45f, 1f, 0.6f);
        supplyText.alignment = TextAlignmentOptions.Right;
        MeterDisplay supplyDisplay = supplyText.gameObject.AddComponent<MeterDisplay>();
        LabSceneKit.Set(supplyDisplay, "display", supplyText);

        // Multimeter: dial OFF -> V -> mA (60 degrees each; the second turn is on a parent so one toggle each),
        // and the LCD readout, with one MeterDisplay per range.
        // The dial is moved under a new parent, which a prefab instance does not allow.
        PrefabUtility.UnpackPrefabInstance(meter, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        Transform dial = LabSceneKit.Child(meter, "Multimeter_Dial");
        var dialTurn2 = new GameObject("DialTurn2").transform;
        dialTurn2.SetParent(dial.parent, false);
        dialTurn2.SetPositionAndRotation(dial.position, dial.rotation);
        dial.SetParent(dialTurn2, true);
        Vector3 dialAxis = LabSceneKit.BLocalDir(meter, dial, Vector3.forward); // Blender Z = up; clockwise seen from above
        HingeController toVolts = LabSceneKit.Hinge(dial.gameObject, dial, dialAxis, 60f);
        HingeController toMilliamps = LabSceneKit.Hinge(dialTurn2.gameObject, dialTurn2, dialAxis, 60f);
        TextMeshPro lcd = LabSceneKit.Text("MeterLCD", meter.transform, LabSceneKit.Socket(meter, "Socket_Display.001") + kit.Up * 0.001f,
            Quaternion.LookRotation(-kit.Up, kit.Fwd), "", new Vector2(0.062f, 0.032f), 0.3f);
        lcd.color = new Color(0.08f, 0.08f, 0.08f);
        lcd.alignment = TextAlignmentOptions.Right;
        lcd.gameObject.AddComponent<BoxCollider>().size = new Vector3(0.07f, 0.04f, 0.01f); // click the display to read it
        MeterDisplay volts = MakeMeter(lcd, "{0:0.00} V");
        MeterDisplay milliamps = MakeMeter(lcd, "{0:0.0} mA");

        // Worksheet: the cover opens on the first record; rows appear as they are written.
        Transform cover = LabSceneKit.Child(book, "LabNotebook_Cover");
        HingeController coverHinge = LabSceneKit.Hinge(book, cover, -LabSceneKit.BLocalDir(book, cover, Vector3.up), -180f);
        Quaternion pageRot = Quaternion.LookRotation(-kit.Up, kit.Fwd);
        TextMeshPro Row(string name, float y, string body) => LabSceneKit.Text(name, book.transform,
            LabSceneKit.BPoint(book, new Vector3(0f, y, 0.0108f)), pageRot, body, new Vector2(0.15f, 0.012f), 0.12f, false);
        TextMeshPro rowV = Row("Row_Voltage", 0.060f, "V across R = 4.00 V");
        TextMeshPro rowI = Row("Row_Current", 0.045f, "I = 40.0 mA");
        TextMeshPro rowR = Row("Row_Resistance", 0.030f, "R = V / I = 100 Ω");

        // ---------------------------------------------------------------- loose parts
        GameObject resistor = kit.Part("ResistorBlock", "ResistorBlock", "100 Ω resistor", S(new Vector3(-0.60f, -0.25f, 0f)), out var resistorGrab);
        // The bulb block is fitted in a close-up, so it starts on the bench at the depth it is fitted at.
        GameObject bulbBlock = kit.Part("BulbBlock", "BulbBlock", "Bulb holder", S(new Vector3(0.25f, BulbBlockAt.y, 0f)), out var bulbGrab);
        GameObject redLead = kit.Part("RedLead", "RedLead", "Red lead", S(new Vector3(-0.05f, -0.27f, 0f)), out var redGrab);
        GameObject blackLead = kit.Part("BlackLead", "BlackLead", "Black lead", S(new Vector3(0.62f, -0.27f, 0f)), out var blackGrab);
        GameObject probes = kit.Part("MeterProbes", "MeterProbes", "Meter probes", S(new Vector3(0.60f, 0.12f, 0f)), out var probesGrab,
            Quaternion.AngleAxis(-90f, kit.Right) * rot); // lying down, tips toward the player

        SnapZoneNew resistorZone = kit.Zone("Zone_Resistor", resistor, resistorGrab, S(ResistorAt));
        SnapZoneNew bulbZone = kit.Zone("Zone_BulbBlock", bulbBlock, bulbGrab, S(BulbBlockAt));
        SnapZoneNew redZone = kit.Zone("Zone_RedLead", redLead, redGrab, S(RedSocket));
        SnapZoneNew blackZone = kit.Zone("Zone_BlackLead", blackLead, blackGrab, S(BlackSocket));
        SnapZoneNew probesZone = kit.Zone("Zone_ProbesAcrossR", probes, probesGrab, S(ProbesVAt));
        Transform probesSeries = kit.Pose("Probes_AmmeterSockets", S(ProbesAAt), rot);
        PourAction moveProbes = LabSceneKit.Pour(probes, null, probesSeries, null, 0f, null, 0f, pourSeconds: 0.01f, moveSeconds: 0.6f);

        // ---------------------------------------------------------------- the bulb and its surprise
        var bulb = new GameObject("BulbGlass");
        bulb.transform.SetParent(bulbBlock.transform, false);
        bulb.transform.SetPositionAndRotation(LabSceneKit.Socket(bulbBlock, "Socket_Bulb.001"), rot);
        var surprise = bulb.AddComponent<SurpriseAnimation>();
        Transform body = SurpriseRig.Attach(surprise, Models + "BulbGlass.fbx", bulb.transform, new Transform[0]);
        Transform glass = LabSceneKit.Child(bulb, "BulbGlass_Glass");
        GameObject lit = GlassCopy(kit, glass, "Glass_Lit", new Color(1f, 0.95f, 0.8f), 1.0f);
        var light = new GameObject("Glow").AddComponent<Light>();
        light.transform.SetParent(lit.transform, false);
        light.type = LightType.Point;
        light.range = 0.5f;
        light.intensity = 0.6f;
        light.color = new Color(1f, 0.93f, 0.8f);
        var colours = new[] { ("Red", Color.red), ("Green", Color.green), ("Blue", new Color(0.2f, 0.4f, 1f)), ("Purple", new Color(0.7f, 0.2f, 1f)) }
            .Select(c => GlassCopy(kit, glass, "Glass_" + c.Item1, c.Item2, 1.03f)).ToArray();
        AddColourCycle(kit, bulb, body, colours);

        // ---------------------------------------------------------------- steps
        var s01 = kit.WalkStep("01_WalkToBench", "Go to the Lab Bench", "Walk up to the lab bench.", board);
        var s02 = kit.SnapStep("02_PlaceResistor", "Place the Resistor",
            "Pick up the 100 Ω resistor and plug it into the circuit board's top row, on the left.", resistor, resistorGrab, resistorZone);
        Quaternion poiGrab = Quaternion.AngleAxis(90f, kit.Fwd) * rot;
        var s03 = kit.PoiStep("03_FitBulb", "Fit the Bulb Holder",
            "Close-up view. Drag the bulb holder to the board, right of the resistor. Press Q or E to turn it so it lies " +
            "flat, then let go to plug it in.", bulbBlock, bulbGrab, bulbZone,
            S(BulbViewFrom), S(BulbViewAt), S(new Vector3(-0.15f, -0.10f, 0.42f)));
        var s04 = kit.SnapStep("04_ConnectRedLead", "Connect the Red Lead",
            "Plug the red lead into the board's + socket. Its other end goes on the supply's red + post.", redLead, redGrab, redZone);
        var s05 = kit.SnapStep("05_ConnectBlackLead", "Connect the Black Lead",
            "Plug the black lead into the board's - socket. Its other end goes on the supply's black - post.", blackLead, blackGrab, blackZone);
        var s06 = kit.ClickStep("06_SetDialToV", "Set the Meter to Volts", "Click the multimeter dial to turn it to V.",
            dial.gameObject, toVolts.ToggleHinges);
        UnityEventTools.AddStringPersistentListener(LabSceneKit.Click(dial.gameObject, s06), volts.ShowText, "0.00 V");
        var s07 = kit.ClickStep("07_PowerOn", "Switch On the Power Supply", "Click the power switch to turn the supply on.",
            rocker.gameObject, rockerHinge.ToggleHinges);
        UnityEvent on = LabSceneKit.Click(rocker.gameObject, s07);
        LabSceneKit.SetActive(on, lit, true);
        LabSceneKit.SetActive(on, glass.gameObject, false);
        UnityEventTools.AddStringPersistentListener(on, supplyDisplay.ShowText, "6.0");
        var s08 = kit.SnapStep("08_MeasureVoltage", "Measure the Voltage",
            "Pick up the meter probes and put their tips in the two sockets on top of the resistor.", probes, probesGrab, probesZone);
        UnityEventTools.AddFloatPersistentListener(LabSceneKit.OnSnap(probesZone), volts.SettleTo, 4.00f);
        var s09 = kit.ClickStep("09_ReadVoltage", "Read the Voltage", "Click the multimeter display to read the voltage.", lcd.gameObject);
        var s10 = kit.ClickStep("10_RecordVoltage", "Record the Voltage", "Click the worksheet to write down the voltage.",
            book, coverHinge.ToggleHinges);
        LabSceneKit.SetActive(LabSceneKit.Click(book, s10), rowV.gameObject, true);
        var s11 = kit.ClickStep("11_SetDialToMA", "Set the Meter to Milliamps", "Click the multimeter dial to turn it to mA.",
            dialTurn2.gameObject, toMilliamps.ToggleHinges);
        UnityEventTools.AddStringPersistentListener(LabSceneKit.Click(dialTurn2.gameObject, s11), milliamps.ShowText, "0.0 mA");
        var s12 = kit.ClickStep("12_ProbesInSeries", "Put the Meter in Series",
            "Click the probes to move them into the two A sockets, so the current flows through the meter.", probes, moveProbes.Pour);
        UnityEventTools.AddFloatPersistentListener(moveProbes.onPoured, milliamps.SettleTo, 40.0f);
        var s13 = kit.ClickStep("13_ReadCurrent", "Read the Current", "Click the multimeter display to read the current.", lcd.gameObject);
        var s14 = kit.ClickStep("14_RecordCurrent", "Record the Current", "Click the worksheet to write down the current and work out R.", book);
        UnityEvent rec = LabSceneKit.Click(book, s14);
        LabSceneKit.SetActive(rec, rowI.gameObject, true);
        LabSceneKit.SetActive(rec, rowR.gameObject, true);
        var s15 = kit.ClickStep("15_PowerOff", "Switch Off the Supply", "Click the power switch to turn the supply off.",
            rocker.gameObject, rockerHinge.ToggleHinges);
        UnityEvent off = LabSceneKit.Click(rocker.gameObject, s15);
        LabSceneKit.SetActive(off, lit, false);
        LabSceneKit.SetActive(off, glass.gameObject, true);
        UnityEventTools.AddStringPersistentListener(off, supplyDisplay.ShowText, "");
        UnityEventTools.AddStringPersistentListener(off, milliamps.ShowText, "0.0 mA");

        kit.ConfigurePoi((bulbBlock, poiGrab));
        kit.FinishSteps(s01, s02, s03, s04, s05, s06, s07, s08, s09, s10, s11, s12, s13, s14, s15);
        kit.Log($"bench {kit.Rig.position}, board {board.transform.position}, bulb {bulb.transform.position}, surprise body {body.name}");
    }

    private static MeterDisplay MakeMeter(TextMeshPro lcd, string format)
    {
        var m = lcd.gameObject.AddComponent<MeterDisplay>();
        LabSceneKit.Set(m, "display", lcd);
        LabSceneKit.Set(m, "format", format);
        LabSceneKit.Set(m, "startOffset", 0.3f);
        return m;
    }

    /// <summary>An emissive copy of the bulb glass, inactive, sitting on the glass (a little larger so it never z-fights).</summary>
    private static GameObject GlassCopy(LabSceneKit kit, Transform glass, string name, Color colour, float scale)
    {
        GameObject copy = Object.Instantiate(glass.gameObject, glass.parent);
        copy.name = name;
        copy.transform.SetPositionAndRotation(glass.position, glass.rotation);
        copy.transform.localScale = glass.localScale * scale;
        Material mat = kit.MakeMaterial("M_OhmsLaw_" + name, new Color(colour.r, colour.g, colour.b, 0.85f), 0f, 0.9f,
            transparent: true, emission: colour * 2.5f);
        copy.GetComponent<Renderer>().sharedMaterial = mat;
        copy.SetActive(false);
        return copy;
    }

    /// <summary>
    /// Copies the bulb's Blender hop clip and adds the colour flashes: red, green, blue, purple over frames 6-45, then
    /// back to whatever the routine shows (steady white, since the supply is on). Puts it in the Surprise state.
    /// </summary>
    private static void AddColourCycle(LabSceneKit kit, GameObject bulb, Transform body, GameObject[] colours)
    {
        var animator = bulb.GetComponentInChildren<Animator>(true);
        var controller = (AnimatorController)animator.runtimeAnimatorController;
        AnimatorState state = controller.layers[0].stateMachine.states.Select(s => s.state).First(s => s.name == "Surprise");
        var source = (AnimationClip)state.motion;

        var clip = new AnimationClip { name = "Surprise", frameRate = source.frameRate };
        foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(source))
            AnimationUtility.SetEditorCurve(clip, b, AnimationUtility.GetEditorCurve(source, b));
        float[] edges = { 6f, 15f, 25f, 35f, 45f };
        for (int i = 0; i < colours.Length; i++)
        {
            string path = AnimationUtility.CalculateTransformPath(colours[i].transform, animator.transform);
            var curve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(edges[i] / 30f, 1f),
                new Keyframe(edges[i + 1] / 30f, 0f), new Keyframe(2f, 0f));
            for (int k = 0; k < curve.length; k++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, k, AnimationUtility.TangentMode.Constant);
                AnimationUtility.SetKeyRightTangentMode(curve, k, AnimationUtility.TangentMode.Constant);
            }
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(GameObject), "m_IsActive"), curve);
        }
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        string clipPath = Root + "/BulbSurprise.anim";
        AssetDatabase.DeleteAsset(clipPath);
        AssetDatabase.CreateAsset(clip, clipPath);
        state.motion = clip;
        EditorUtility.SetDirty(controller);
        kit.Log($"bulb surprise: {AnimationUtility.GetCurveBindings(clip).Length} curves on {animator.name} (hop on {body.name})");
    }
}
