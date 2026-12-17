using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > Labs > Furnish All Labs (standard room): gives every lab the same benches, cabinets, shelves, sink and safety
/// fittings (StandardLabRoom, copied from MttAssay), so the rooms look alike. Per lab it replaces the StandardLabRoom root
/// with a fresh full copy, then removes only the pieces that come near one of the lab's own parts or the walk to them.
/// Extraction and HPLC keep the furniture their props stand on or that runs a step; the rest of their own decor is
/// switched off under "OriginalDecor (off)" and the standard set takes its place, mapped onto their room shell.
/// MttAssay is the source room and is left alone. Saves each scene; writes Logs/RoomFurnisher.txt. Does not bake.
/// </summary>
public static class RoomFurnisher
{
    private const string Source = "Assets/Scenes/MttAssay.unity";
    private const float Margin = 1.5f;      // as the lab builders use
    private const float OriginalMargin = 0.6f; // the original labs' props stand among furniture already

    public static readonly string[] KitLabs =
    {
        "PumpStation", "WaterQuality", "OhmsLaw", "Titration", "BloodPressure", "GelElectrophoresis",
        "StreakPlate", "FlameTest",
    };
    public static readonly string[] OriginalLabs = { "Extraction", "HplcLab" };

    // Roots that are never the station: player, networking, UI, cameras, lighting, bake helpers.
    private static readonly string[] NotStation =
    {
        "PC_Player", "XR ", "XRI ", "NetworkManager", "EventSystem", "LoadingScreen", "Floating Display", "Cinemachine",
        "=====", "Directional Light", "Reflection Probe", "Adaptive Probe", "ProbeVolume", "BakePrep_", "Confetti",
        "GrabShadow", "GrabbedShadow", "DropShadow", "ProgressWheel", "POI", "Main Panel", "TextLocations", "raptor", "Raptor",
    };

    private static StringBuilder _log;
    private static void Log(string s) => _log.AppendLine("  " + s);

    [MenuItem("Tools/Labs/Furnish All Labs (standard room)")]
    public static void FurnishAll()
    {
        if (EditorApplication.isPlaying) return;
        _log = new StringBuilder();
        string back = SceneManager.GetActiveScene().path;
        try
        {
            foreach (string lab in KitLabs.Concat(OriginalLabs))
            {
                EditorUtility.DisplayProgressBar("Furnishing labs", lab, 0f);
                Furnish(lab);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/RoomFurnisher.txt", _log.ToString());
            if (!string.IsNullOrEmpty(back) && File.Exists(back)) EditorSceneManager.OpenScene(back, OpenSceneMode.Single);
        }
        Debug.Log("[RoomFurnisher] done; Logs/RoomFurnisher.txt");
    }

    [MenuItem("Tools/Labs/Furnish Open Lab (standard room)")]
    public static void FurnishOpen()
    {
        _log = new StringBuilder();
        Furnish(SceneManager.GetActiveScene().name);
        File.WriteAllText("Logs/RoomFurnisher.txt", _log.ToString());
    }

    private static void Furnish(string lab)
    {
        _log.AppendLine($"===== {lab}");
        Scene scene = EditorSceneManager.OpenScene($"Assets/Scenes/{lab}.unity", OpenSceneMode.Single);
        Scene source = EditorSceneManager.OpenScene(Source, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            Transform srcShell = Shell(source), dstShell = Shell(scene);
            if (srcShell == null || dstShell == null) { Log("no room shell found; skipped"); return; }
            Matrix4x4 map = dstShell.localToWorldMatrix * srcShell.worldToLocalMatrix;
            Log($"room shell {Path(dstShell)} (map scale {map.lossyScale.x:0.000}, turn {map.rotation.eulerAngles.y:0})");

            foreach (GameObject old in scene.GetRootGameObjects().Where(r => r.name == StandardLabRoom.RootName))
            {
                Log($"replaced old {old.name} ({old.transform.childCount} pieces)");
                Object.DestroyImmediate(old);
            }

            Transform player = scene.GetRootGameObjects().FirstOrDefault(r => r.name.Contains("PC_Player"))?.transform;
            List<Bounds> work;
            float margin;
            bool original = OriginalLabs.Contains(lab);
            if (!original)
            {
                GameObject rig = scene.GetRootGameObjects().FirstOrDefault(r => r.name == lab + "Lab" || r.name == lab);
                if (rig == null) { Log("no lab rig root found; skipped"); return; }
                work = rig.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds).ToList();
                margin = Margin;
                Log($"station {rig.name}: {work.Count} parts");
            }
            else
            {
                // The shell's own floor and ceiling (HPLC had its floor renderer off, so the garden showed through).
                foreach (Transform part in dstShell.parent)
                    if ((part.name == "Floor" || part.name == "Ceiling") && part.TryGetComponent(out Renderer pr) && !(pr.enabled && part.gameObject.activeSelf))
                    {
                        pr.enabled = true;
                        part.gameObject.SetActive(true);
                        Log($"switched on the room's {part.name}");
                    }
                work = OriginalStation(scene, dstShell);
                margin = OriginalMargin;
            }

            Transform room = StandardLabRoom.CopyInto(source, scene, map, Log);
            StandardLabRoom.ClearAround(room, work, player != null ? player.position : (Vector3?)null, margin, Log);
            Log("pieces: " + string.Join(", ", room.Cast<Transform>().Select(t => t.name)));

            BakePrep.PrepareScene(scene, Log);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Log("saved");
        }
        finally
        {
            if (source.IsValid() && source.isLoaded) EditorSceneManager.CloseScene(source, true);
        }
    }

    /// <summary>The visible room shell: the active Interior_Walls with the largest floor plan.</summary>
    private static Transform Shell(Scene scene) =>
        scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Renderer>(false))
            .Where(r => r.name == "Interior_Walls" && r.enabled)
            .OrderByDescending(r => r.bounds.size.x * r.bounds.size.z)
            .Select(r => r.transform).FirstOrDefault();

    /// <summary>
    /// For Extraction and HPLC: switches their own decor off (keeping what holds a prop or runs a step) and returns
    /// the boxes the standard furniture has to stay clear of.
    /// </summary>
    private static List<Bounds> OriginalStation(Scene scene, Transform shell)
    {
        // Their own decor: the pieces of the furniture groups under Structure/STATIC, beside the room shell.
        var decor = new List<Transform>();
        foreach (GameObject root in scene.GetRootGameObjects().Where(r => r.name == "Structure"))
        {
            Transform stat = root.transform.Find("STATIC");
            if (stat == null) continue;
            foreach (Transform t in stat)
            {
                if (!t.gameObject.activeSelf || t.GetComponentsInChildren<Renderer>(true).Length == 0) continue;
                if (shell.IsChildOf(t)) continue; // the room shell itself
                if (t.name == "RoomBuilding" || t.name == "RoomObjects")
                    decor.AddRange(t.Cast<Transform>().Where(c => c.gameObject.activeSelf));
                else if (t.name.StartsWith("Chair") || t.name == "CabinetIsland")
                    decor.Add(t);
            }
        }

        // Lab objects: anything carrying a project script (grabbables, snap zones, steps, machines), outside the decor.
        var labParts = new List<(Transform t, Bounds b)>();
        foreach (MonoBehaviour mb in scene.GetRootGameObjects()
                     .Where(r => !NotStation.Any(n => r.name.StartsWith(n) || r.name.Contains(n)))
                     .SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true)))
        {
            if (mb == null || !IsProjectScript(mb) || decor.Any(d => mb.transform.IsChildOf(d))) continue;
            Bounds? b = BoundsOf(mb.transform, 4f);
            labParts.Add((mb.transform, b ?? new Bounds(mb.transform.position, Vector3.one * 0.2f)));
        }

        // Decor that a lab object sits on, or that carries a project script itself (a step's sink, the HPLC machine), stays.
        var station = new List<Bounds>();
        var kept = new List<string>();
        var off = new List<Transform>();
        foreach (Transform d in decor)
        {
            Bounds? db = BoundsOf(d, 100f);
            if (db == null) continue;
            bool scripted = d.GetComponentsInChildren<MonoBehaviour>(true).Any(IsProjectScript);
            bool holds = labParts.Any(p => Holds(db.Value, p.b));
            if (scripted || holds) { kept.Add(d.name + (scripted ? " (script)" : " (holds a prop)")); station.Add(db.Value); }
            else off.Add(d);
        }

        var stores = scene.GetRootGameObjects().Where(r => r.name == "OriginalDecor (off)").OrderByDescending(r => r.transform.childCount).ToList();
        foreach (GameObject empty in stores.Skip(1).Where(r => r.transform.childCount == 0)) Object.DestroyImmediate(empty);
        GameObject store = stores.FirstOrDefault();
        if (store == null)
        {
            store = new GameObject("OriginalDecor (off)");
            SceneManager.MoveGameObjectToScene(store, scene);
            store.SetActive(false);
        }
        foreach (Transform d in off) d.SetParent(store.transform, true);
        Log($"own decor kept: {string.Join(", ", kept)}");
        Log($"own decor switched off ({off.Count}): {string.Join(", ", off.Select(d => d.name))}");

        // Clear the standard furniture away from the lab objects that are in the room and from the kept decor.
        Bounds roomBox = shell.GetComponent<Renderer>().bounds;
        roomBox.Expand(new Vector3(0f, 10f, 0f));
        foreach (var p in labParts)
            if (p.b.size.magnitude < 4f && roomBox.Contains(p.b.center) && p.t.gameObject.activeInHierarchy) station.Add(p.b);
        Log($"station: {station.Count} boxes");
        return station;
    }

    // A lab object stands on (or in) the piece: inside its floor plan, its base between the piece's base and 0.6 m above its top.
    private static bool Holds(Bounds piece, Bounds prop)
    {
        Vector3 c = prop.center;
        return c.x > piece.min.x && c.x < piece.max.x && c.z > piece.min.z && c.z < piece.max.z
               && prop.min.y > piece.min.y - 0.05f && prop.min.y < piece.max.y + 0.6f;
    }

    private static bool IsProjectScript(MonoBehaviour mb)
    {
        if (mb == null) return false;
        string asm = mb.GetType().Assembly.GetName().Name;
        return asm == "Assembly-CSharp" && mb.GetType().Name != "HoverName";
    }

    private static Bounds? BoundsOf(Transform t, float maxSize)
    {
        Bounds? b = null;
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
        {
            if (r.bounds.size.magnitude > maxSize) continue;
            if (b == null) b = r.bounds;
            else { Bounds e = b.Value; e.Encapsulate(r.bounds); b = e; }
        }
        return b;
    }

    private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
}
