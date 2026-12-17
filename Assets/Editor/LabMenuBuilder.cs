using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Builds Assets/Scenes/Menu.unity: a lab select menu with one picture button per lab.
/// Run from Tools > Lab Menu, or headless with -executeMethod LabMenuBuilder.BuildFromCommandLine.
/// </summary>
public static class LabMenuBuilder
{
    private const string MenuScenePath = "Assets/Scenes/Menu.unity";
    private const string ThumbnailFolder = "Assets/Menu/Thumbnails";
    private const string GardenScenePath = "Assets/Scenes/Bkg_Garden.unity";
    private const string XRRigPrefabPath = "Assets/Samples/XR Interaction Toolkit/3.3.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";

    // Every lab in StudyConfig (12), in study order.
    private static List<(string scene, string title)> Labs => LabFigureCapture.AllLabs();

    // Same XR, OpenXR, Oculus and input settings the source project registered.
    private static readonly (string key, string guid)[] ConfigObjects =
    {
        ("com.unity.xr.management.loader_settings", "e3aee76b9372917449aef639e2f74814"),
        ("com.unity.xr.openxr.settings4", "87b413c5a910b15498a98200731b1754"),
        ("Unity.XR.Oculus.Settings", "6a97c2817188d4841ada344f880dd2a1"),
        ("com.unity.input.settings.actions", "b609ff2729f932c45a76b46ce2ef7a65"),
    };

    [MenuItem("Tools/Lab Menu/Rebuild Menu Scene")]
    public static void RebuildMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildAll(captureThumbnails: !HasAllThumbnails());
    }

    [MenuItem("Tools/Lab Menu/Recapture Thumbnails And Rebuild")]
    public static void RecaptureAndRebuild()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildAll(captureThumbnails: true);
    }

    public static void BuildFromCommandLine()
    {
        BuildAll(captureThumbnails: true);
        VerifyScenes();
    }

    // Logs missing scripts and dangling object references in every scene the menu can reach.
    [MenuItem("Tools/Lab Menu/Check Scenes For Missing References")]
    public static void VerifyScenes()
    {
        var paths = new List<string> { MenuScenePath, GardenScenePath };
        foreach (var lab in Labs) paths.Add($"Assets/Scenes/{lab.scene}.unity");

        foreach (var path in paths)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            int missingScripts = 0, brokenRefs = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                    if (missing > 0)
                    {
                        missingScripts += missing;
                        Debug.LogWarning($"[LabMenuBuilder] Missing script on '{GetPath(t)}' in {path}");
                    }

                    foreach (var component in t.GetComponents<Component>())
                    {
                        if (component == null) continue;
                        var it = new SerializedObject(component).GetIterator();
                        while (it.NextVisible(true))
                        {
                            if (it.propertyType == SerializedPropertyType.ObjectReference
                                && it.objectReferenceValue == null
                                && it.objectReferenceInstanceIDValue != 0)
                            {
                                brokenRefs++;
                                Debug.LogWarning($"[LabMenuBuilder] Broken reference {component.GetType().Name}.{it.propertyPath} on '{GetPath(t)}' in {path}");
                            }
                        }
                    }
                }
            }
            Debug.Log($"[LabMenuBuilder] VERIFY {path}: missing scripts={missingScripts}, broken references={brokenRefs}");
        }
    }

    private static string GetPath(Transform t) => t.parent == null ? t.name : GetPath(t.parent) + "/" + t.name;

    private static void BuildAll(bool captureThumbnails)
    {
        if (captureThumbnails) CaptureThumbnails();
        BuildMenuScene();
        ConfigureBuildSettings();
        Debug.Log("[LabMenuBuilder] Done.");
    }

    private static bool HasAllThumbnails()
    {
        foreach (var lab in Labs)
            if (!File.Exists(ThumbnailPath(lab.scene))) return false;
        return true;
    }

    private static string ThumbnailPath(string scene) => $"{ThumbnailFolder}/{scene}.png";

    private static void CaptureThumbnails()
    {
        Directory.CreateDirectory(ThumbnailFolder);
        foreach (var lab in Labs)
            LabFigureCapture.Capture(lab.scene, 960, 540, ThumbnailPath(lab.scene));

        AssetDatabase.Refresh();
        foreach (var lab in Labs)
        {
            if (AssetImporter.GetAtPath(ThumbnailPath(lab.scene)) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
        }
    }

    private static void BuildMenuScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var light = new GameObject("Directional Light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        floor.transform.localScale = new Vector3(2f, 1f, 2f);

        var desktopCamera = new GameObject("Desktop Camera");
        desktopCamera.tag = "MainCamera";
        desktopCamera.transform.position = new Vector3(0f, 1.6f, 0f);
        var deskCam = desktopCamera.AddComponent<Camera>();
        deskCam.nearClipPlane = 0.05f;
        desktopCamera.AddComponent<AudioListener>();

        var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(XRRigPrefabPath);
        GameObject xrRig = null;
        Camera xrCamera = null;
        if (rigPrefab != null)
        {
            xrRig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
            xrRig.transform.position = Vector3.zero;
            xrCamera = xrRig.GetComponentInChildren<Camera>(true);
            xrRig.SetActive(false);
        }
        else
        {
            Debug.LogWarning($"[LabMenuBuilder] XR rig prefab missing at {XRRigPrefabPath}; the menu will be desktop only.");
        }

        var eventSystem = new GameObject("EventSystem");
        eventSystem.AddComponent<EventSystem>();
        eventSystem.AddComponent<XRUIInputModule>();

        var canvas = BuildCanvas(out var cardParent);

        var menuGo = new GameObject("Lab Select Menu");
        var menu = menuGo.AddComponent<LabSelectMenu>();
        var so = new SerializedObject(menu);
        so.FindProperty("xrRig").objectReferenceValue = xrRig;
        so.FindProperty("xrCamera").objectReferenceValue = xrCamera;
        so.FindProperty("desktopCamera").objectReferenceValue = desktopCamera;
        so.FindProperty("menuCanvas").objectReferenceValue = canvas;
        so.ApplyModifiedPropertiesWithoutUndo();

        foreach (var lab in Labs)
            BuildLabCard(cardParent, lab.scene, lab.title, menu);

        EditorSceneManager.SaveScene(scene, MenuScenePath);
        Debug.Log($"[LabMenuBuilder] Saved {MenuScenePath}.");
        SavePreview(deskCam, "Logs/MenuPreview.png");
    }

    // What the desktop player sees on opening the Menu (the world-space canvas renders in this camera).
    private static void SavePreview(Camera cam, string path)
    {
        var rt = new RenderTexture(1920, 1080, 24);
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = null;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        RenderTexture.active = null;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
    }

    private static Canvas BuildCanvas(out RectTransform cardParent)
    {
        var canvasGo = new GameObject("Menu Canvas", typeof(RectTransform));
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvasGo.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
        canvasGo.AddComponent<GraphicRaycaster>();
        canvasGo.AddComponent<TrackedDeviceGraphicRaycaster>();

        var rect = (RectTransform)canvasGo.transform;
        rect.sizeDelta = new Vector2(1800f, 1150f);
        rect.position = new Vector3(0f, 1.6f, 2.4f);
        rect.localScale = Vector3.one * 0.002f;

        var panel = CreateUI("Panel", rect);
        Stretch(panel);
        var panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        panelImage.type = Image.Type.Sliced;
        panelImage.color = new Color(0.12f, 0.14f, 0.18f, 0.95f);

        var title = CreateText("Title", rect, "Choose a lab", 64f, FontStyles.Bold);
        title.rectTransform.anchorMin = new Vector2(0f, 1f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.pivot = new Vector2(0.5f, 1f);
        title.rectTransform.anchoredPosition = new Vector2(0f, -40f);
        title.rectTransform.sizeDelta = new Vector2(0f, 90f);

        cardParent = CreateUI("Labs", rect);
        cardParent.anchorMin = new Vector2(0f, 0f);
        cardParent.anchorMax = new Vector2(1f, 1f);
        cardParent.offsetMin = new Vector2(50f, 50f);
        cardParent.offsetMax = new Vector2(-50f, -150f);
        // 4 x 3 grid for the 12 labs (cell size fits 1700 x 1000 of card area).
        var layout = cardParent.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(400f, 305f);
        layout.spacing = new Vector2(26f, 26f);
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = 4;
        layout.childAlignment = TextAnchor.MiddleCenter;

        return canvas;
    }

    private static void BuildLabCard(RectTransform parent, string sceneName, string title, LabSelectMenu menu)
    {
        var card = CreateUI(title, parent);
        var bg = card.gameObject.AddComponent<Image>();
        bg.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;

        var button = card.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;
        var colors = button.colors;
        colors.normalColor = new Color(0.85f, 0.88f, 0.92f);
        colors.highlightedColor = Color.white;
        colors.pressedColor = new Color(0.6f, 0.75f, 1f);
        button.colors = colors;
        UnityEventTools.AddStringPersistentListener(button.onClick, new UnityAction<string>(menu.LoadLab), sceneName);

        var pictureRect = CreateUI("Picture", card);
        pictureRect.anchorMin = new Vector2(0f, 0.2f);
        pictureRect.anchorMax = new Vector2(1f, 1f);
        pictureRect.offsetMin = new Vector2(10f, 0f);
        pictureRect.offsetMax = new Vector2(-10f, -10f);
        var picture = pictureRect.gameObject.AddComponent<Image>();
        picture.preserveAspect = true;
        picture.raycastTarget = false;
        picture.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ThumbnailPath(sceneName));
        if (picture.sprite == null) picture.color = new Color(0.3f, 0.35f, 0.42f);

        var label = CreateText("Label", card, title, 30f, FontStyles.Bold);
        label.color = new Color(0.1f, 0.12f, 0.16f);
        label.rectTransform.anchorMin = new Vector2(0f, 0f);
        label.rectTransform.anchorMax = new Vector2(1f, 0.2f);
        label.rectTransform.offsetMin = Vector2.zero;
        label.rectTransform.offsetMax = Vector2.zero;
    }

    private static RectTransform CreateUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static TextMeshProUGUI CreateText(string name, Transform parent, string text, float size, FontStyles style)
    {
        var tmp = CreateUI(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return tmp;
    }

    // Menu first, then every lab and the garden; any other scene already listed (Practice,
    // Assessment, End) is kept after them.
    private static void ConfigureBuildSettings()
    {
        var paths = new List<string> { MenuScenePath };
        paths.AddRange(Labs.Select(l => $"Assets/Scenes/{l.scene}.unity"));
        paths.Add(GardenScenePath);
        paths.AddRange(EditorBuildSettings.scenes.Select(sc => sc.path));
        EditorBuildSettings.scenes = paths.Distinct().Where(File.Exists)
            .Select(pth => new EditorBuildSettingsScene(pth, true)).ToArray();

        foreach (var (key, guid) in ConfigObjects)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadMainAssetAtPath(path);
            if (key == "com.unity.input.settings.actions" && asset != null)
            {
                // Project-wide actions point at the InputActionAsset itself.
                asset = AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(path);
            }

            if (asset == null)
            {
                Debug.LogWarning($"[LabMenuBuilder] Config object '{key}' not found (guid {guid}).");
                continue;
            }
            EditorBuildSettings.AddConfigObject(key, asset, true);
        }

        AssetDatabase.SaveAssets();
    }
}
