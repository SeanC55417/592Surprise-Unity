using UnityEngine;
using LiquidVolumeFX;
using System.Collections;
using UnityEngine.Events;

[RequireComponent(typeof(LiquidVolume))]
public class CustomLiquidVolumeController : MonoBehaviour
{
    /* "Note: This script's multi-layer functions have Evil Str Parsing" */
    
    private LiquidVolume liquidVolume;
    private Coroutine drainCoroutine;
    private int liquidSetAlpha = 255;  // Hard-coded bc no alpha parsing
    private void Awake()
    {
        liquidVolume = GetComponent<LiquidVolume>();
    }

    /// <summary>
    /// Parses and applies a color string for either Single or Multi-layer mode.
    /// </summary>
    public void SetLiquidColor(string input)
    {
        if (liquidVolume == null)
        {
            Debug.LogWarning("LiquidVolume component not found!");
            return;
        }

        // Multi-layer: format is "0#000000"
        if (liquidVolume.detail == DETAIL.Multiple && input.Contains("#"))
        {
            string[] parts = input.Split('#');
            if (parts.Length == 2 && int.TryParse(parts[0], out int layerIndex))
            {
                if (TryParseHexColor("#" + parts[1], out Color color))
                {
                    if (IsValidLayerIndex(layerIndex))
                    {
                        color.a = liquidSetAlpha / 255f;

                        Debug.Log("Color Alpha set: " + color.a);
                        liquidVolume.liquidLayers[layerIndex].color = color;
                        liquidVolume.UpdateLayers(true);
                        Debug.Log($"Set Layer {layerIndex} color to {input}");
                    }
                }
                else
                {
                    Debug.LogWarning($"Invalid color format: {input}");
                }
            }
        }
        // Single-layer: format is "#ABCDEF"
        else if (input.StartsWith("#"))
        {
            if (TryParseHexColor(input, out Color color))
            {
                liquidVolume.liquidColor1 = color;
                liquidVolume.UpdateLayers(true);
                Debug.Log($"Set Single Layer color to {input}");
            }
            else
            {
                Debug.LogWarning($"Invalid color format: {input}");
            }
        }
        else
        {
            Debug.LogWarning($"Invalid input for color: {input}");
        }
    }

    /// <summary>
    /// Parses and applies a liquid amount string for either Single or Multi-layer mode.
    /// </summary>
    public void SetLiquidAmount(string input)
    {
        if (liquidVolume == null)
        {
            Debug.LogWarning("LiquidVolume component not found!");
            return;
        }

        // Multi-layer: format is "0#0.1"
        if (liquidVolume.detail == DETAIL.Multiple && input.Contains("#"))
        {
            string[] parts = input.Split('#');
            if (parts.Length == 2 && int.TryParse(parts[0], out int layerIndex) && float.TryParse(parts[1], out float amount))
            {
                if (IsValidLayerIndex(layerIndex))
                {
                    liquidVolume.liquidLayers[layerIndex].amount = Mathf.Clamp01(amount);
                    liquidVolume.UpdateLayers(true);
                    Debug.Log($"Set Layer {layerIndex} amount to {amount}");
                }
            }
            else
            {
                Debug.LogWarning($"Invalid format for multi-layer amount: {input}");
            }
        }
        // Single-layer: format is "#0.5"
        else if (input.StartsWith("#") && float.TryParse(input.Substring(1), out float singleAmount))
        {
            liquidVolume.level = Mathf.Clamp01(singleAmount);
            liquidVolume.UpdateLayers(true);
            Debug.Log($"Set Single Layer amount to {singleAmount}");
        }
        else
        {
            Debug.LogWarning($"Invalid input for liquid amount: {input}");
        }
    }

    /// <summary>
    /// Parses and starts draining the liquid amount over time.
    /// </summary>
    public void ParseAndStartDraining(string input)
    {
        if (liquidVolume == null)
        {
            Debug.LogWarning("LiquidVolume component not found!");
            return;
        }

        // Multi-layer: format is "0#0.1"
        if (liquidVolume.detail == DETAIL.Multiple && input.Contains("#"))
        {
            string[] parts = input.Split('#');
            if (parts.Length == 2 && int.TryParse(parts[0], out int layerIndex) && float.TryParse(parts[1], out float drainSpeed))
            {
                if (IsValidLayerIndex(layerIndex))
                {
                    StartDraining(drainSpeed, layerIndex);
                    Debug.Log($"Started draining Layer {layerIndex} at {drainSpeed} per second.");
                }
            }
            else
            {
                Debug.LogWarning($"Invalid format for multi-layer draining: {input}");
            }
        }
        // Single-layer: format is "#0.1"
        else if (input.StartsWith("#") && float.TryParse(input.Substring(1), out float singleDrainSpeed))
        {
            StartDraining(singleDrainSpeed);
            Debug.Log($"Started draining Single Layer at {singleDrainSpeed} per second.");
        }
        else
        {
            Debug.LogWarning($"Invalid input for draining: {input}");
        }
    }

    /// <summary>
    /// Lowers the liquid amount over time.
    /// </summary>
    public void StartDraining(float drainSpeed = 0.1f, int targetLayer = -1)
    {
        if (drainCoroutine != null)
            StopCoroutine(drainCoroutine);

        drainCoroutine = StartCoroutine(DrainLiquidOverTime(drainSpeed, targetLayer));
    }

    /// <summary>
    /// Coroutine to smoothly decrease liquid amount over time.
    /// </summary>
    private IEnumerator DrainLiquidOverTime(float drainSpeed, int targetLayer)
    {
        if (liquidVolume.detail == DETAIL.Multiple && targetLayer >= 0)
        {
            if (!IsValidLayerIndex(targetLayer)) yield break;

            while (liquidVolume.liquidLayers[targetLayer].amount > 0)
            {
                liquidVolume.liquidLayers[targetLayer].amount -= drainSpeed * Time.deltaTime;
                liquidVolume.liquidLayers[targetLayer].amount = Mathf.Max(0, liquidVolume.liquidLayers[targetLayer].amount);
                liquidVolume.UpdateLayers(true);
                yield return null;
            }
        }
        else
        {
            while (liquidVolume.level > 0)
            {
                liquidVolume.level -= drainSpeed * Time.deltaTime;
                liquidVolume.level = Mathf.Max(0, liquidVolume.level);
                liquidVolume.UpdateLayers(true);
                yield return null;
            }
        }

        drainCoroutine = null;
        Debug.Log("Draining complete.");
    }

    /// <summary>
    /// Stops the draining coroutine.
    /// </summary>
    public void StopDraining()
    {
        if (drainCoroutine != null)
        {
            StopCoroutine(drainCoroutine);
            drainCoroutine = null;
        }
    }

    /// <summary>
    /// Validates whether the given layer index is within the valid range.
    /// </summary>
    private bool IsValidLayerIndex(int layerIndex)
    {
        if (layerIndex < 0 || layerIndex >= liquidVolume.liquidLayers.Length)
        {
            Debug.LogWarning($"Invalid layer index: {layerIndex}");
            return false;
        }
        return true;
    }

    /// <summary>
    /// Parses a hex color string to Unity's Color format.
    /// </summary>
    private bool TryParseHexColor(string hex, out Color color)
    {
        if (!hex.StartsWith("#"))
            hex = "#" + hex;

        liquidSetAlpha = hex switch
        {
            "#3EA655" => 150,
            "#FFFFFF" => 70,
            _ => 255
        };

        return ColorUtility.TryParseHtmlString(hex, out color);
    }
}
