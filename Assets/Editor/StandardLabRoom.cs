using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// The standard lab room shared by the study labs: MttAssay's benches, cabinets, shelves, sink and safety fittings,
/// kept as plain scenery. A lab builder that starts from a copy of MttAssay keeps these roots while it cleans the
/// scene, calls Keep, and calls ClearAround once its own rig is placed, so every lab gets the same furniture.
/// Nothing here can be grabbed, highlighted, animated or heard.
/// </summary>
public static class StandardLabRoom
{
    public const string RootName = "StandardLabRoom";

    // MttAssay roots that are furniture rather than MTT props.
    private static readonly HashSet<string> FurnitureRoots = new()
    {
        "RoomBuilding", "CabinetIsland", "TableCabinets", "CabinetTableMedium", "CabinetTableSmall",
        "CabinetTableXLarge", "CabinetTableXLarge (1)", "CabinetTableXLarge1",
    };

    // Furniture that is another lab's equipment or subject, so it could cue that lab's procedure.
    private static readonly HashSet<string> Excluded = new() { "Waterbath", "autoclave", "HERBAL Poster" };

    public static bool IsFurniture(string rootName) => FurnitureRoots.Contains(rootName);

    /// <summary>
    /// Moves the furniture under one StandardLabRoom root, one child per piece, and strips it down to meshes and
    /// solid colliders. Call it after the MTT roots are removed.
    /// </summary>
    public static Transform Keep(Scene scene, Action<string> log)
    {
        var room = new GameObject(RootName).transform;
        SceneManager.MoveGameObjectToScene(room.gameObject, scene);
        Assemble(room, scene.GetRootGameObjects().Where(r => IsFurniture(r.name)).Select(r => (r, OnePiece(r))).ToList(), log);
        return room;
    }

    /// <summary>
    /// Copies the furniture of the source room (MttAssay) into another scene under a new StandardLabRoom root.
    /// map takes the source's room shell onto the target's (identity for labs built in the MttAssay room; a shift,
    /// turn and uniform scale for the original labs, whose room shell is the same mesh placed elsewhere).
    /// </summary>
    public static Transform CopyInto(Scene source, Scene target, Matrix4x4 map, Action<string> log)
    {
        var room = new GameObject(RootName).transform;
        SceneManager.MoveGameObjectToScene(room.gameObject, target);
        Quaternion turn = map.rotation;
        float scale = map.lossyScale.x;
        var copies = new List<(GameObject, bool)>();
        foreach (GameObject root in source.GetRootGameObjects())
        {
            if (!IsFurniture(root.name)) continue;
            GameObject copy = Object.Instantiate(root);
            copy.name = root.name;
            copy.SetActive(root.activeSelf);
            SceneManager.MoveGameObjectToScene(copy, target);
            Transform t = copy.transform;
            t.SetPositionAndRotation(map.MultiplyPoint3x4(root.transform.position), turn * root.transform.rotation);
            t.localScale = root.transform.localScale * scale;
            copies.Add((copy, OnePiece(root)));
        }
        Assemble(room, copies, log);
        return room;
    }

    // A prefab or a root with its own mesh is one piece; a plain group (RoomBuilding) holds several.
    private static bool OnePiece(GameObject root) =>
        PrefabUtility.IsOutermostPrefabInstanceRoot(root) || root.GetComponent<Renderer>() != null;

    private static void Assemble(Transform room, List<(GameObject root, bool onePiece)> roots, Action<string> log)
    {
        var kept = new List<string>();
        foreach ((GameObject root, bool onePiece) in roots)
        {
            kept.Add(root.name);
            Unpack(root);
            if (onePiece)
            {
                root.transform.SetParent(room, true);
                continue;
            }
            for (int i = root.transform.childCount - 1; i >= 0; i--)
                root.transform.GetChild(i).SetParent(room, true);
            Object.DestroyImmediate(root);
        }

        var excluded = new List<string>();
        foreach (Transform t in room.GetComponentsInChildren<Transform>(true).Where(t => Excluded.Contains(t.name)).ToList())
        {
            if (t == null) continue;
            excluded.Add(t.name);
            Object.DestroyImmediate(t.gameObject);
        }

        int stripped = Strip(room.gameObject);
        foreach (Transform t in room.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic |
                StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);

        log($"standard room: kept {string.Join(", ", kept)}; left out {string.Join(", ", excluded)}; " +
            $"stripped {stripped} components; {room.childCount} pieces");
    }

    /// <summary>
    /// Removes every piece of furniture that comes within margin metres (on the floor plan) of any one part of the lab's
    /// rig, or of the walk from the player's spawn to the rig, so the station and the way to it stay clear while the
    /// rest of the room keeps its furniture. Each part counts on its own, so a rig with parts far apart does not clear
    /// the whole floor between them.
    /// </summary>
    public static void ClearAround(Transform room, Transform rig, Transform player, float margin, Action<string> log)
    {
        if (room == null || rig == null) return;
        var work = rig.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds).ToList();
        if (work.Count == 0) work.Add(new Bounds(rig.position, Vector3.zero));
        ClearAround(room, work, player != null ? player.position : (Vector3?)null, margin, log);
    }

    /// <summary>As above, for a station given as a set of boxes (the original labs, whose props are spread over roots).</summary>
    public static void ClearAround(Transform room, IList<Bounds> work, Vector3? player, float margin, Action<string> log)
    {
        if (room == null || work.Count == 0) return;
        var boxes = new List<Bounds>();
        foreach (Bounds w in work)
        {
            Bounds b = w;
            b.Expand(new Vector3(margin * 2f, 1000f, margin * 2f)); // only the floor plan matters
            boxes.Add(b);
        }
        if (player != null)
        {
            // The walk from the spawn to the nearest edge of the station, 1.5 m wide.
            Bounds all = work[0];
            foreach (Bounds w in work) all.Encapsulate(w);
            Vector3 from = player.Value, to = all.ClosestPoint(new Vector3(from.x, all.center.y, from.z));
            float len = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(to.x, to.z));
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / 0.75f));
            for (int i = 0; i <= steps; i++)
                boxes.Add(new Bounds(Vector3.Lerp(from, to, i / (float)steps), new Vector3(1.5f, 1000f, 1.5f)));
        }

        var cleared = new List<string>();
        for (int i = room.childCount - 1; i >= 0; i--)
        {
            Transform piece = room.GetChild(i);
            Bounds? b = BoundsOf(piece);
            if (b == null || !boxes.Any(w => w.Intersects(b.Value))) continue;
            cleared.Add(piece.name);
            Object.DestroyImmediate(piece.gameObject);
        }
        log($"standard room: cleared {cleared.Count} pieces around the station ({string.Join(", ", cleared)}); " +
            $"{room.childCount} left");
    }

    private static void Unpack(GameObject root)
    {
        var instances = root.GetComponentsInChildren<Transform>(true)
            .Select(t => t.gameObject)
            .Where(PrefabUtility.IsOutermostPrefabInstanceRoot)
            .ToList();
        foreach (GameObject go in instances)
        {
            if (go == null || !PrefabUtility.IsPartOfPrefabInstance(go)) continue;
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }
    }

    // Keeps transforms, meshes, LOD groups and solid colliders. Scripts go first, then whatever they required.
    private static int Strip(GameObject root)
    {
        int count = 0;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            count += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);

        Component[] all = root.GetComponentsInChildren<Component>(true);
        foreach (Component c in all.Where(c => c != null && !Keeps(c)).OrderBy(Order).ToList())
        {
            if (c == null) continue;
            Object.DestroyImmediate(c);
            count++;
        }
        return count;
    }

    private static bool Keeps(Component c) => c switch
    {
        Transform => true,
        MeshFilter => true,
        MeshRenderer => true,
        LODGroup => true,
        Collider col => !col.isTrigger,
        _ => false,
    };

    private static int Order(Component c) => c switch
    {
        MonoBehaviour => 0,
        Joint => 1,
        ParticleSystem => 1,
        Rigidbody => 3,
        _ => 2,
    };

    private static Bounds? BoundsOf(Transform t)
    {
        Bounds? b = null;
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
        {
            if (b == null) b = r.bounds;
            else { Bounds e = b.Value; e.Encapsulate(r.bounds); b = e; }
        }
        return b;
    }
}
