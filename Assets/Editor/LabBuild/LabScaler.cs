using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The standard lab room (kept from MttAssay), its furniture and PC_Player are built about 1.8x real size: counters
/// stand ~1.65 m, doors ~3.6 m, the player's eye is at 2.25 m. The Blender lab kits are real size, so after a lab
/// builder has assembled its station at real size, Apply scales the whole station up about its floor point to match.
///
/// What it touches: the station root (bench, models, snap zones, poses, texts: all scale together), the step objects
/// under the Steps root (their positions and POI views spread out with the station; instruction panels and walk-in
/// triggers keep their heights, only lifted by how much the work surface rose), the POI drag area, and the furniture
/// cleared around the now larger station. Runtime scripts work in the parts' local space or on world transforms that
/// scale with the station, so nothing else needs to change.
/// </summary>
public static class LabScaler
{
    /// <summary>Station scale that matches the room. 1 turns the scaling off.</summary>
    public const float RoomScale = 1.8f;

    public static void Apply(Transform station, Transform stepsRoot, Transform room, Transform player,
        PlanarObjectInteractor poi, float workHeight, Action<string> log, float scale = RoomScale)
    {
        if (station == null || Mathf.Approximately(scale, 1f)) return;
        Vector3 origin = station.position;
        float lift = (scale - 1f) * workHeight;

        Vector3 Spread(Vector3 p) => origin + (p - origin) * scale;
        Vector3 SpreadFlat(Vector3 p)
        {
            Vector3 s = Spread(p);
            return new Vector3(s.x, p.y + lift, s.z);
        }

        // Step objects: remember every world position first, then move (parents before children).
        if (stepsRoot != null)
        {
            var all = stepsRoot.GetComponentsInChildren<Transform>(true).Where(t => t != stepsRoot).ToList();
            var before = all.ToDictionary(t => t, t => t.position);
            foreach (Transform t in all)
            {
                bool panel = t.TryGetComponent(out UIAnchorPoint _) || t.name == "UIAnchorPoint";
                // Only boxes the player walks into keep their height. A box a held part goes into (the loop tip in
                // the flame, the bottle in the tank) belongs to the station and scales with it.
                bool walkIn = t.parent == stepsRoot && t.TryGetComponent(out BoxCollider b) && b.isTrigger && IsWalkIn(t);
                if (panel) t.position = SpreadFlat(before[t]);
                else if (walkIn)
                {
                    t.position = new Vector3(Spread(before[t]).x, before[t].y, Spread(before[t]).z);
                    var box = t.GetComponent<BoxCollider>();
                    box.size = new Vector3(box.size.x * scale, box.size.y, box.size.z * scale);
                }
                else
                {
                    t.position = Spread(before[t]);
                    if (t.parent == stepsRoot && t.TryGetComponent(out BoxCollider touch) && touch.isTrigger)
                    {
                        touch.size *= scale;
                        touch.center *= scale;
                    }
                }
            }
        }

        station.localScale *= scale;

        if (poi != null)
        {
            var so = new SerializedObject(poi);
            so.FindProperty("poiAreaDepth").floatValue *= scale;
            so.FindProperty("poiAreaWidth").floatValue *= scale;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        StandardLabRoom.ClearAround(room, station, player, 1.5f, log);
        log?.Invoke($"scaled the station x{scale} about {origin} to match the room (work surface now {workHeight * scale:0.00} m)");
    }

    /// <summary>A trigger step whose required colliders include the player (a CharacterController), not a held part.</summary>
    public static bool IsWalkIn(Transform t)
    {
        if (!t.TryGetComponent(out TriggerEnterStep step)) return true;
        var prop = new SerializedObject(step).FindProperty("collidersToPutInTrigger");
        if (prop == null || prop.arraySize == 0) return true;
        for (int i = 0; i < prop.arraySize; i++)
            if (prop.GetArrayElementAtIndex(i).objectReferenceValue is CharacterController) return true;
        return false;
    }

    /// <summary>
    /// Scenes built before the walk-in test above kept their touch boxes (held part into a zone) at real-size height,
    /// under the scaled bench. Tools > Labs > Fix Touch Triggers moves them to where the scaled station put them.
    /// </summary>
    [MenuItem("Tools/Labs/Fix Touch Triggers (Streak Plate, Water Quality)")]
    public static void FixTouchTriggers()
    {
        foreach (string scene in new[] { "StreakPlate", "WaterQuality" })
        {
            var s = UnityEditor.SceneManagement.EditorSceneManager.OpenScene($"Assets/Scenes/{scene}.unity");
            Transform steps = s.GetRootGameObjects().First(r => r.name == "====== Steps =======").transform;
            Transform rig = s.GetRootGameObjects().First(r => r.name == scene + "Lab").transform;
            float scale = rig.localScale.y;
            Vector3 origin = rig.position;
            var sb = new System.Text.StringBuilder();
            foreach (Transform t in steps)
            {
                if (!t.TryGetComponent(out BoxCollider box) || !box.isTrigger || IsWalkIn(t)) continue;
                // Real-size work heights are all under 1.3 m; once scaled they sit above the 1.6 m bench top.
                if (t.position.y - origin.y > 1.3f) continue; // already fixed
                Vector3 p = t.position;
                t.position = new Vector3(p.x, origin.y + (p.y - origin.y) * scale, p.z);
                box.size = new Vector3(box.size.x, box.size.y * scale, box.size.z);
                box.center *= scale;
                sb.AppendLine($"{scene}/{t.name}: y {p.y:0.000} -> {t.position.y:0.000}, size {box.size}");
                EditorUtility.SetDirty(t);
                EditorUtility.SetDirty(box);
            }
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(s);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(s);
            System.IO.File.AppendAllText("Logs/FixTouchTriggers.txt", sb.ToString());
        }
    }
}
