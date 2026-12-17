using UnityEngine;

/// <summary>Shared look for the study's screen panels (Menu study panel, Assessment, End).</summary>
public static class StudyGUI
{
    private static GUIStyle _rich, _small, _title, _body, _button;

    public static GUIStyle Rich => _rich ??= new GUIStyle(GUI.skin.label) { richText = true, fontSize = 16 };
    public static GUIStyle Small => _small ??= new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 11 };
    public static GUIStyle Title => _title ??= new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, wordWrap = true, alignment = TextAnchor.MiddleCenter };
    public static GUIStyle Body => _body ??= new GUIStyle(GUI.skin.label) { fontSize = 19, wordWrap = true, richText = true };
    public static GUIStyle Button => _button ??= new GUIStyle(GUI.skin.button) { fontSize = 17, wordWrap = true, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(14, 14, 8, 8) };

    /// <summary>A centered panel scaled to the screen. Call EndPanel after drawing its contents.</summary>
    public static void BeginPanel(float width = 820f, float height = 620f)
    {
        float scale = Mathf.Min(1f, Screen.width / (width + 40f), Screen.height / (height + 40f));
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, Vector3.one * scale);
        float w = Screen.width / scale, h = Screen.height / scale;
        GUILayout.BeginArea(new Rect((w - width) / 2f, (h - height) / 2f, width, height), GUI.skin.box);
        GUILayout.Space(12);
    }

    public static void EndPanel()
    {
        GUILayout.EndArea();
        GUI.matrix = Matrix4x4.identity;
    }

    public static void FreeCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
