using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Shared by every lab builder: hooks a Blender surprise clip up to a lab's surprise target.
///
/// The Blender FBX has a top-level empty "SurpriseHop" at the part's pivot, plus
/// optional extras (a smoke ring...), in the target model's own Blender coordinates, and one take, the surprise.
/// Attach drops that FBX under the target at the model's frame, moves the part's meshes under SurpriseHop, adds an
/// Animator (Idle + Surprise states) and points the target's SurpriseAnimation at it. The clip only moves
/// SurpriseHop around its rest pose, so it works wherever the part sits in the scene.
/// </summary>
public static class SurpriseRig
{
    /// <param name="surprise">The SurpriseAnimation on the lab's surprise target.</param>
    /// <param name="fbxPath">The surprise FBX exported from Blender.</param>
    /// <param name="modelFrame">The model whose Blender coordinates the FBX uses (often the target itself).</param>
    /// <param name="moveUnderHop">Child objects that should move with the surprise.</param>
    /// <param name="moveTargetMesh">Also move a mesh that sits on the target's own GameObject.</param>
    /// <returns>The transform the clip moves (SurpriseHop, or a labanim "<Prop>_Body").</returns>
    public static Transform Attach(SurpriseAnimation surprise, string fbxPath, Transform modelFrame,
                                   IEnumerable<Transform> moveUnderHop, bool moveTargetMesh = false)
    {
        AnimationClip clip = ImportClip(fbxPath);
        AnimatorController controller = MakeController(fbxPath, clip);

        GameObject target = surprise.gameObject;
        if (PrefabUtility.IsPartOfPrefabInstance(target))
            PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(target),
                                               PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        var rig = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        rig.name = "Surprise";
        rig.transform.SetParent(target.transform, false);
        rig.transform.SetPositionAndRotation(modelFrame.position, modelFrame.rotation);
        rig.transform.localScale = Vector3.one;

        // Position curves identify the animated transform. Depending on the FBX hierarchy,
        // this may be "SurpriseHop", "<Prop>_Body" or the root of a single-object file.
        string hopPath = AnimationUtility.GetCurveBindings(clip)
            .Where(b => b.type == typeof(Transform) && b.propertyName.StartsWith("m_LocalPosition"))
            .Select(b => b.path)
            .OrderBy(p => p == "SurpriseHop" || p.EndsWith("_Body") ? 0 : 1)
            .FirstOrDefault();
        if (hopPath == null) throw new System.Exception($"Surprise rig: the clip in {fbxPath} moves nothing");
        Transform hop = hopPath == "" ? rig.transform : rig.transform.Find(hopPath);
        GameObject animated = rig; // the object the clip's paths start from
        if (hop == rig.transform)
        {
            // An FBX with one top-level object imports with that object as the root. Its curves then sit on the
            // root path and hold model-space values, so it gets the Animator and a parent at the model's frame.
            animated = hop.gameObject;
            rig = new GameObject("Surprise");
            rig.transform.SetParent(target.transform, false);
            rig.transform.SetPositionAndRotation(modelFrame.position, modelFrame.rotation);
            hop.SetParent(rig.transform, false);
        }
        if (hop == null) throw new System.Exception($"Surprise rig: {fbxPath} has no '{hopPath}'. Children: " +
                                                    string.Join(", ", rig.GetComponentsInChildren<Transform>(true).Select(t => t.name)));
        clip.SampleAnimation(animated, 0f); // rest pose = the clip's first frame, before the part is moved under it

        foreach (Transform t in moveUnderHop.Where(t => t != null))
            t.SetParent(hop, true);

        if (moveTargetMesh && target.TryGetComponent(out MeshFilter filter) && target.TryGetComponent(out MeshRenderer renderer))
        {
            var mesh = new GameObject(target.name + "_Mesh");
            mesh.transform.SetParent(hop, false);
            mesh.transform.SetPositionAndRotation(target.transform.position, target.transform.rotation);
            mesh.transform.localScale = Vector3.one;
            mesh.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            mesh.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            Object.DestroyImmediate(renderer);
            Object.DestroyImmediate(filter);
        }

        var animator = animated.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        var so = new SerializedObject(surprise);
        so.FindProperty("animator").objectReferenceValue = animator;
        so.FindProperty("stateName").stringValue = "Surprise";
        so.ApplyModifiedPropertiesWithoutUndo();
        return hop;
    }

    /// <summary>Generic rig, one clip named Surprise, played once.</summary>
    private static AnimationClip ImportClip(string fbxPath)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(fbxPath);
        if (importer == null) throw new System.Exception("Surprise rig: missing " + fbxPath);
        ModelImporterClipAnimation[] clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
        if (clips.Length == 0) throw new System.Exception("Surprise rig: no animation in " + fbxPath);

        ModelImporterClipAnimation c = clips[0];
        bool dirty = importer.animationType != ModelImporterAnimationType.Generic || !importer.importAnimation ||
                     clips.Length != 1 || c.name != "Surprise" || c.loopTime || c.lockRootPositionXZ;
        if (dirty)
        {
            c.name = "Surprise";
            c.loopTime = false;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = true;
            importer.clipAnimations = new[] { c };
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<AnimationClip>().First(a => a.name == "Surprise");
    }

    private static AnimatorController MakeController(string fbxPath, AnimationClip clip)
    {
        string path = Path.Combine(Path.GetDirectoryName(fbxPath), Path.GetFileNameWithoutExtension(fbxPath) + ".controller")
            .Replace('\\', '/');
        AssetDatabase.DeleteAsset(path);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState idle = sm.AddState("Idle");
        AnimatorState surprise = sm.AddState("Surprise");
        surprise.motion = clip;
        sm.defaultState = idle;
        AssetDatabase.SaveAssets();
        return controller;
    }
}
