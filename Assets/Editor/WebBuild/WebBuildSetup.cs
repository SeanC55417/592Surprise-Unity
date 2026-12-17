using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Web build of the study app. Tools > Web Build:
///  - Apply Web Settings: player settings for the browser (WebGL 2, gzip with decompression fallback so plain
///    static hosts like GitHub Pages and itch.io work without server headers, 4 GB memory cap, DXT textures).
///  - Build WebGL: applies the settings, switches the platform if needed and builds every enabled scene to
///    Builds/Web. Writes Logs/WebBuild.txt with the file sizes.
///  - Build WebGPU (experimental): same, with WebGPU first and WebGL 2 as the fallback, to Builds/WebGPU.
/// Only WebGL player settings change; Android/Quest and Standalone settings are left alone.
/// </summary>
public static class WebBuildSetup
{
    const string WebOut = "Builds/Web";
    const string WebGpuOut = "Builds/WebGPU";
    const string LogPath = "Logs/WebBuild.txt";

    // Global texture cap for the web build only (source textures and Android overrides are untouched).
    // The garden and some HPLC sprites have 4K-8K sources; 2048 keeps them sharp and the download smaller.
    public const int MaxTextureSize = 2048;

    [MenuItem("Tools/Web Build/Apply Web Settings")]
    public static void ApplySettings() => ApplySettings(false);

    public static void ApplySettings(bool webGpu)
    {
        var nbt = NamedBuildTarget.WebGL;

        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;   // works on hosts that can't set Content-Encoding
        PlayerSettings.WebGL.dataCaching = true;              // repeat visits load from the browser cache
        PlayerSettings.WebGL.nameFilesAsHashes = true;        // a new build never mixes with cached old files
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.WebGL.threadsSupport = false;          // threads need COOP/COEP headers most hosts lack
        PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
        PlayerSettings.WebGL.initialMemorySize = 256;
        PlayerSettings.WebGL.maximumMemorySize = 4096;
        PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
        PlayerSettings.WebGL.showDiagnostics = false;
        PlayerSettings.WebGL.template = "APPLICATION:Default";
        PlayerSettings.WebGL.closeOnQuit = false;

        PlayerSettings.SetManagedStrippingLevel(nbt, ManagedStrippingLevel.Low);
        PlayerSettings.SetIl2CppCodeGeneration(nbt, Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.SetIl2CppCompilerConfiguration(nbt, Il2CppCompilerConfiguration.Master);
        PlayerSettings.stripEngineCode = true;

        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, webGpu
            ? new[] { GraphicsDeviceType.WebGPU, GraphicsDeviceType.OpenGLES3 }
            : new[] { GraphicsDeviceType.OpenGLES3 });

        // Desktop browsers (PC study) all read BC/DXT. Cap texture size for the web build only.
        EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.DXT;
        EditorUserBuildSettings.overrideMaxTextureSize = MaxTextureSize;
        EditorUserBuildSettings.development = false;

        AssetDatabase.SaveAssets();
        Debug.Log($"[WebBuild] Web settings applied ({(webGpu ? "WebGPU + WebGL 2" : "WebGL 2")}).");
    }

    [MenuItem("Tools/Web Build/Build WebGL")]
    public static void BuildWebGL() => Build(false);

    [MenuItem("Tools/Web Build/Build WebGPU (experimental)")]
    public static void BuildWebGpu() => Build(true);

    const string GardenLighting = "Assets/VRMPAssets/Settings/XRMPTLightingSettings(Low).lighting";
    const string BakeLogPath = "Logs/BakeAll.txt";

    /// <summary>
    /// Bakes every lab scene (BakePrep.BakeScenes) and the background garden with non-directional lightmaps
    /// (WebGPU only supports those), then builds WebGPU with a WebGL 2 fallback. Runs for a long time.
    /// Unsaved changes in the open scene are discarded.
    /// </summary>
    [MenuItem("Tools/Web Build/Bake All Lighting Then Build WebGPU")]
    public static void BakeAllThenBuildWebGpu()
    {
        if (BakeAllNonDirectional()) Build(true);
    }

    [MenuItem("Tools/Web Build/Bake All Lighting (non-directional)")]
    public static void BakeAllMenu() => BakeAllNonDirectional();

    public static bool BakeAllNonDirectional()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        foreach (var ls in new[] { BakePrep.EnsureSettings(), AssetDatabase.LoadAssetAtPath<LightingSettings>(GardenLighting) })
        {
            if (ls == null || ls.directionalityMode == LightmapsMode.NonDirectional) continue;
            ls.directionalityMode = LightmapsMode.NonDirectional;
            EditorUtility.SetDirty(ls);
        }
        AssetDatabase.SaveAssets();

        var scenes = BakePrep.BakeScenes.Concat(new[] { "Bkg_Garden" }).ToArray();
        var sb = new StringBuilder($"Bake all (non-directional) {DateTime.Now:yyyy-MM-dd HH:mm}\n");
        File.WriteAllText(BakeLogPath, sb.ToString());
        bool ok = true;
        foreach (string name in scenes)
        {
            string path = $"Assets/Scenes/{name}.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) { sb.AppendLine($"{name}: missing"); continue; }
            var t = DateTime.Now;
            try
            {
                // Lightmapping.Bake is synchronous; BakeMultipleScenes returned at once here without baking.
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                Lightmapping.Clear();
                bool baked = Lightmapping.Bake();
                EditorSceneManager.SaveScene(scene);
                if (!baked) ok = false;
                sb.AppendLine($"{name}: {(baked ? "baked" : "BAKE FAILED")}, {LightmapSettings.lightmaps.Length} lightmaps, " +
                              $"{(LightmapSettings.lightmapsMode == LightmapsMode.NonDirectional ? "non-directional" : "DIRECTIONAL")}, " +
                              $"{(DateTime.Now - t).TotalMinutes:0.0} min");
            }
            catch (Exception e)
            {
                ok = false;
                sb.AppendLine($"{name}: FAILED {e.Message}");
                Debug.LogException(e);
            }
            File.WriteAllText(BakeLogPath, sb.ToString());
        }
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        sb.AppendLine(ok ? "Done" : "Done with failures");
        File.WriteAllText(BakeLogPath, sb.ToString());
        Debug.Log($"[WebBuild] Bake all finished. Report: {BakeLogPath}");
        return ok;
    }

    // For command-line builds: Unity -batchmode -quit -projectPath . -executeMethod WebBuildSetup.BuildWebGLBatch
    public static void BuildWebGLBatch()
    {
        var report = Build(false);
        EditorApplication.Exit(report != null && report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    public static BuildReport Build(bool webGpu)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL &&
            !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL))
        {
            Debug.LogError("[WebBuild] Could not switch to the Web platform. Is the Web Build Support module installed?");
            return null;
        }

        ApplySettings(webGpu);

        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        string outDir = webGpu ? WebGpuOut : WebOut;
        if (Directory.Exists(outDir)) Directory.Delete(outDir, true);

        var started = DateTime.Now;
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outDir,
            target = BuildTarget.WebGL,
            targetGroup = BuildTargetGroup.WebGL,
            options = BuildOptions.None,
        });

        WriteLog(report, outDir, scenes, DateTime.Now - started, webGpu);
        return report;
    }

    static void WriteLog(BuildReport report, string outDir, string[] scenes, TimeSpan took, bool webGpu)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Web build {DateTime.Now:yyyy-MM-dd HH:mm}  ({(webGpu ? "WebGPU + WebGL 2" : "WebGL 2")})");
        sb.AppendLine($"Result: {report.summary.result}, {report.summary.totalErrors} errors, {report.summary.totalWarnings} warnings, took {took.TotalMinutes:0.0} min");
        sb.AppendLine($"Output: {Path.GetFullPath(outDir)}");
        sb.AppendLine($"Scenes ({scenes.Length}): {string.Join(", ", scenes.Select(Path.GetFileNameWithoutExtension))}");
        sb.AppendLine();

        if (Directory.Exists(outDir))
        {
            long total = 0;
            foreach (var f in Directory.GetFiles(outDir, "*", SearchOption.AllDirectories).OrderByDescending(f => new FileInfo(f).Length))
            {
                long len = new FileInfo(f).Length;
                total += len;
                string flag = len > 100L * 1024 * 1024 ? "   <-- over GitHub Pages' 100 MB file limit" : "";
                sb.AppendLine($"{len / 1048576.0,9:0.0} MB  {f.Substring(outDir.Length + 1)}{flag}");
            }
            sb.AppendLine($"{total / 1048576.0,9:0.0} MB  total");
        }

        foreach (var step in report.steps)
            foreach (var m in step.messages.Where(m => m.type == LogType.Error || m.type == LogType.Exception))
                sb.AppendLine($"ERROR [{step.name}] {m.content}");

        Directory.CreateDirectory("Logs");
        File.WriteAllText(LogPath, sb.ToString());
        Debug.Log($"[WebBuild] {report.summary.result}. Report: {LogPath}");
    }
}
