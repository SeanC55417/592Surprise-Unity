using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Lets the web build hand a text file to the browser as a download (Assets/Plugins/WebGL/WebDownload.jslib).
/// Browsers only allow this from a click, so call it from a button. Elsewhere it does nothing.
/// </summary>
public static class WebDownload
{
    public static bool Supported => Application.platform == RuntimePlatform.WebGLPlayer;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void WebDownloadText(string fileName, string text);
#endif

    public static void SaveText(string fileName, string text)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        WebDownloadText(fileName, text);
#else
        Debug.Log($"[WebDownload] {fileName} ({text.Length} chars): only the web build downloads files.");
#endif
    }
}
