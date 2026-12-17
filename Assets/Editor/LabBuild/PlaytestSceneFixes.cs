using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Scene fixes found by the playtest driver (2026-12-13), applied to the built scenes without a rebuild (a rebuild
/// asks for confirmation). The builders carry the same values, so a later rebuild keeps them.
/// Tools > Labs > Apply Playtest Scene Fixes. Safe to run again.
/// </summary>
public static class PlaytestSceneFixes
{
    [MenuItem("Tools/Labs/Apply Playtest Scene Fixes")]
    public static void Apply()
    {
        var log = new System.Text.StringBuilder();
        StreakPlateSceneBuilder.ResizeTouchZones();
        log.AppendLine("StreakPlate: flame and colony touch zones resized");

        var s = EditorSceneManager.OpenScene("Assets/Scenes/WaterQuality.unity");
        Transform rig = s.GetRootGameObjects().First(r => r.name == "WaterQualityLab").transform;
        Transform steps = s.GetRootGameObjects().First(r => r.name == "====== Steps =======").transform;
        float k = rig.localScale.y;
        const float benchH = 0.9f;
        Vector3 Bench(Vector3 b) => rig.TransformPoint(new Vector3(b.x, benchH + b.z, b.y));

        Transform dip = steps.Find("02_CollectSample");
        if (dip != null && dip.TryGetComponent(out BoxCollider box))
        {
            box.size = WaterQualitySceneBuilder.DipSize * k;
            box.center = WaterQualitySceneBuilder.DipCenter * k;
            EditorUtility.SetDirty(box);
            log.AppendLine($"WaterQuality: dip box {box.size} centre {box.center}");
        }
        Transform tube = steps.Find("12_StandTube");
        if (tube != null)
        {
            Transform view = tube.Find("POIView");
            Vector3 from = Bench(WaterQualitySceneBuilder.TubeViewFrom), at = Bench(WaterQualitySceneBuilder.TubeViewAt);
            if (view != null) view.SetPositionAndRotation(from, Quaternion.LookRotation(at - from, Vector3.up));
            Transform anchor = tube.Find("UIAnchorPoint");
            if (anchor != null) anchor.position = Bench(WaterQualitySceneBuilder.TubePanel);
            log.AppendLine($"WaterQuality: tube close-up from {from} at {at}");
        }
        EditorSceneManager.MarkSceneDirty(s);
        EditorSceneManager.SaveScene(s);

        // Ohm's Law: the bulb close-up looked across the black lead's cable, which caught the cursor.
        s = EditorSceneManager.OpenScene("Assets/Scenes/OhmsLaw.unity");
        rig = s.GetRootGameObjects().First(r => r.name == "OhmsLawLab").transform;
        steps = s.GetRootGameObjects().First(r => r.name == "====== Steps =======").transform;
        Transform bulbView = steps.Find("03_FitBulb/POIView");
        if (bulbView != null)
        {
            Vector3 from = Bench(OhmsLawSceneBuilder.BulbViewFrom), at = Bench(OhmsLawSceneBuilder.BulbViewAt);
            bulbView.SetPositionAndRotation(from, Quaternion.LookRotation(at - from, Vector3.up));
            log.AppendLine($"OhmsLaw: bulb close-up from {from} at {at}");
        }
        EditorSceneManager.MarkSceneDirty(s);
        EditorSceneManager.SaveScene(s);
        // Gel: the power supply's Run and Stop caps sat under the bench top, out of reach of every click.
        s = EditorSceneManager.OpenScene("Assets/Scenes/GelElectrophoresis.unity");
        foreach (PushButtonPress press in s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PushButtonPress>(true))
                     .Where(p => p.name.StartsWith("PowerSupply_")))
        {
            Vector3 before = press.transform.position;
            GelElectrophoresisSceneBuilder.PlaceButtonOnFront(press.gameObject);
            var so = new SerializedObject(press);
            so.FindProperty("localPressDirection").vector3Value = press.transform.InverseTransformDirection(
                press.transform.parent.TransformDirection(LabSceneKit.B(Vector3.up))).normalized;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(press.transform);
            log.AppendLine($"Gel: {press.name} {before} -> {press.transform.position}");
        }
        EditorSceneManager.MarkSceneDirty(s);
        EditorSceneManager.SaveScene(s);
        // Extraction: "Pour our sample into the separatory funnel" waits for its fill collider to be filled, but none
        // was set (also so in HERBAL_LAB), so the close-up could never end. It is the funnel the water step fills.
        s = EditorSceneManager.OpenScene("Assets/Scenes/Extraction.unity");
        var fillSteps = s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PlanarInteractionStep>(true)).ToList();
        PlanarInteractionStep pour = fillSteps.FirstOrDefault(st => st.name == "15_PourSampleIntoFunnel");
        PlanarInteractionStep water = fillSteps.FirstOrDefault(st => st.name.EndsWith("13_FillSeparatoryFunnelWater"));
        if (pour != null && water != null)
        {
            var so = new SerializedObject(pour);
            var funnel = new SerializedObject(water).FindProperty("fillCollider").objectReferenceValue;
            if (so.FindProperty("fillCollider").objectReferenceValue == null && funnel != null)
            {
                so.FindProperty("fillCollider").objectReferenceValue = funnel;
                so.ApplyModifiedPropertiesWithoutUndo();
                log.AppendLine($"Extraction: 15_PourSampleIntoFunnel now completes when {funnel.name} is filled");
            }
        }
        EditorSceneManager.MarkSceneDirty(s);
        EditorSceneManager.SaveScene(s);
        System.IO.File.AppendAllText("Logs/PlaytestSceneFixes.txt", log.ToString());
    }
}
