using LiquidVolumeFX;
using UnityEngine;
using UnityEngine.Events;

public class ActionOnSnapObject : MonoBehaviour
{
    [Tooltip("SnapZone to reference when performing the action")]
    [SerializeField] private SnapZone targetSnapZone;

    [Tooltip("Events to invoke on the SnapObject in the SnapZone")]
    public UnityEvent<SnapObject> onPerformAction;

    /// <summary>
    /// Call this from another script to trigger the defined events on the SnapObject inside the SnapZone.
    /// </summary>
    public void PerformAction()
    {
        SnapObject snapObject = GetCurrentSnapObject();
        if (snapObject == null) return;

        onPerformAction.Invoke(snapObject);
    }

    /// <summary>
    /// Returns the current SnapObject in the SnapZone, or null if not available.
    /// </summary>
    private SnapObject GetCurrentSnapObject()
    {
        if (targetSnapZone == null)
        {
            Debug.LogWarning($"{nameof(ActionOnSnapObject)}: No SnapZone assigned.");
            return null;
        }

        SnapObject snapObject = targetSnapZone.objectSetInSnapZone;
        if (snapObject == null)
        {
            Debug.Log($"{nameof(ActionOnSnapObject)}: No SnapObject currently in SnapZone.");
        }

        return snapObject;
    }

    /// <summary>
    /// Returns the LiquidVolume on the current SnapObject, or null if not found.
    /// </summary>
        private LiquidVolume GetLiquidVolumeFromSnapObject()
        {
            SnapObject snapObject = GetCurrentSnapObject();
            if (snapObject == null) return null;

            // First, try to get it directly on the object
            if (snapObject.TryGetComponent(out LiquidVolume liquidVolume))
            {
                return liquidVolume;
            }

            // Otherwise, try to find it in children
            liquidVolume = snapObject.GetComponentInChildren<LiquidVolume>();
            if (liquidVolume != null)
            {
                Debug.Log($"{snapObject.name}: Found LiquidVolume in children.");
                return liquidVolume;
            }

            Debug.LogError($"{snapObject.name}: Missing LiquidVolume component (not found on object or children).");
            return null;
        }

    public void SetLiquidAlpha(int alpha)
    {
        LiquidVolume liquid = GetLiquidVolumeFromSnapObject();
        if (liquid == null) return;
        
        Color color = liquid.liquidColor1;
        color.a = alpha;
        liquid.liquidColor1 = color;
    }

    public void SetLiquidLevel(float level)
    {
        LiquidVolume liquid = GetLiquidVolumeFromSnapObject();
        if (liquid == null) return;

        liquid.finalAlphaMultiplier = level > 0 ? 1f : 0f;
        
        liquid.level = level;
    }

    public void SetLiquidColor(string color)
    {
        LiquidVolume liquid = GetLiquidVolumeFromSnapObject();
        if (liquid == null) return;

        TryParseHexColor(color, out Color parsedColor);
        liquid.liquidColor1 = parsedColor;
    }

    public void UpdateLiquid()
    {
        LiquidVolume liquid = GetLiquidVolumeFromSnapObject();
        liquid.UpdateMaterialProperties();
    }

    private bool TryParseHexColor(string hex, out Color color)
    {
        if (!hex.StartsWith("#"))
            hex = "#" + hex;

        return ColorUtility.TryParseHtmlString(hex, out color);
    }
}
