using UnityEngine;

/// <summary>
/// Stretches the Spring model: scales the coil along its local Y (pivot at the top of the coil)
/// and moves the bottom hook down by the same amount, so the hooks keep their shape.
/// Anything hung from the bottom hook (e.g. the MassHanger) should be a child of it.
/// </summary>
[ExecuteAlways]
public class SpringStretch : MonoBehaviour
{
    [Header("Parts")]
    [Tooltip("Spring_Coil child of the Spring model.")]
    public Transform coil;

    [Tooltip("Spring_BottomHook child of the Spring model.")]
    public Transform bottomHook;

    [Header("Stretch")]
    [Tooltip("Coil length at rest in metres (45 mm for the modelled spring).")]
    public float restLength = 0.045f;

    [Tooltip("Extension beyond the rest length in metres. Negative squashes the coil (for cartoon effects), down to 10% of its rest length.")]
    public float extension = 0f;

    private void Update()
    {
        Apply();
    }

    /// <summary>
    /// Sets the extension (metres) and updates the spring immediately.
    /// </summary>
    public void SetExtension(float metres)
    {
        extension = Mathf.Max(-0.9f * restLength, metres);
        Apply();
    }

    private void Apply()
    {
        if (coil == null || bottomHook == null || restLength <= 0f) return;

        float length = Mathf.Max(0.1f * restLength, restLength + extension);
        Vector3 scale = coil.localScale;
        scale.y = length / restLength;
        coil.localScale = scale;

        // The coil's pivot is its top and the hook's pivot is the coil's bottom end,
        // both children of the Spring root.
        bottomHook.localPosition = coil.localPosition + Vector3.down * length;
    }
}
