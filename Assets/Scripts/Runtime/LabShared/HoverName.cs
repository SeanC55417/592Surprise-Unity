using TMPro;
using UnityEngine;

/// <summary>
/// The name shown just under the crosshair while the player looks at an object (PlayerController's hover raycast,
/// when GlobalOptions.ShowNamesOnHover is on). Grabbables use their GrabbableObject.objectName; put this on anything
/// else (a machine, a bottle you click) to give it a name, or on a grabbable to override its objectName.
/// The hit can be any collider under the object. The bottom-of-screen text is made the first time it is needed.
/// </summary>
public class HoverName : MonoBehaviour
{
    public string label;

    private static TextMeshProUGUI _text;

    /// <summary>The hover name for whatever this collider belongs to, or null.</summary>
    public static string For(Collider hit)
    {
        if (hit == null) return null;
        var named = hit.GetComponentInParent<HoverName>();
        if (named != null && !string.IsNullOrWhiteSpace(named.label)) return named.label;
        var grab = hit.GetComponentInParent<GrabbableObject>();
        if (grab != null && !string.IsNullOrWhiteSpace(grab.objectName)) return grab.objectName;
        return null;
    }

    public static void Show(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) { Hide(); return; }
        if (_text == null) MakeText();
        name = name.Trim();
        if (!(name.Length > 1 && char.IsLower(name[0]) && char.IsUpper(name[1]))) // keep "pH meter"
            name = char.ToUpper(name[0]) + name.Substring(1);
        _text.text = name;
        _text.gameObject.SetActive(true);
    }

    public static void Hide()
    {
        if (_text != null) _text.gameObject.SetActive(false);
    }

    private static void MakeText()
    {
        var canvasGo = new GameObject("HoverNameCanvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        var go = new GameObject("HoverName");
        go.transform.SetParent(canvasGo.transform, false);
        _text = go.AddComponent<TextMeshProUGUI>();
        _text.raycastTarget = false;
        _text.alignment = TextAlignmentOptions.Top;
        _text.fontSize = 34;
        _text.fontStyle = FontStyles.Bold;
        _text.color = Color.white;
        _text.outlineWidth = 0.25f;
        _text.outlineColor = new Color32(0, 0, 0, 220);
        RectTransform rt = _text.rectTransform;
        // Just under the crosshair: the bottom of the screen holds the instruction caption (TextPanel).
        rt.anchorMin = new Vector2(0.2f, 0.5f);
        rt.anchorMax = new Vector2(0.8f, 0.5f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -40f);
        rt.sizeDelta = new Vector2(0f, 80f);
        go.SetActive(false);
    }
}
