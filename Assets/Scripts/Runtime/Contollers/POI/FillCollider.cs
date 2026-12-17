using LiquidVolumeFX;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class FillCollider : MonoBehaviour
{
    public ParticleSystem allowedSource;
    public LiquidVolume liquidVolume;
    [Range(0, 1)] public float maxFill = 1f;
    public float fillSpeedPercent = 1f;

    [SerializeField] private UnityEvent OnFill = new UnityEvent();

    [Header("Optional")]
    public bool showFillVisual = false;
    [SerializeField] GameObject fillVisual;
    [SerializeField] Image fillBar;

    [Header("Multi-layer (optional)")]
    public bool useMultiLayer = false;
    public int targetLayer = 0; // Only used if useMultiLayer is true

    public bool hotFixAutoForBrokeML = false;
    public UnityEvent hotFixEvent;

    private bool showingFillVisual = false;
    private bool liquidAlphaSet = false;
    private bool complete = false;

    private void OnParticleCollision(GameObject other)
    {
        if (!enabled || complete || allowedSource == null || other != allowedSource.gameObject)
        {
            return;
        }

        if (!liquidAlphaSet)
        {
            liquidVolume.finalAlphaMultiplier = 1f;
            liquidAlphaSet = true;
        }

        if (showFillVisual && !showingFillVisual)
        {
            if (fillVisual != null)
            {
                fillVisual.SetActive(true);
            }
            showingFillVisual = true;
        }

        // One particle collision notification per frame. Keep the configured rate at 60 fps.
        float fillAmount = fillSpeedPercent * 0.01f * 60f * Mathf.Min(Time.deltaTime, 0.1f);

        if (hotFixAutoForBrokeML)
        {
            hotFixEvent.Invoke();
            hotFixAutoForBrokeML = false;
        }

        // Multi-layer logic
        if (liquidVolume.detail == DETAIL.Multiple && useMultiLayer)
        {
            if (targetLayer < 0 || targetLayer >= liquidVolume.liquidLayers.Length)
            {
                return;
            }

            var layer = liquidVolume.liquidLayers[targetLayer];

            if (layer.amount >= maxFill)
            {
                fillVisual?.SetActive(false);
                complete = true;
                return;
            }

            float newLevel = Mathf.Min(layer.amount + fillAmount, maxFill);
            layer.amount = newLevel;
            liquidVolume.UpdateLayers(true);

            if (showFillVisual && fillBar != null)
            {
                fillBar.fillAmount = newLevel / maxFill;
            }

            if (layer.amount >= maxFill)
            {
                PlayerEvents.PlayerFilledCollider.Invoke(this);
                OnFill.Invoke();
                complete = true;
                enabled = false;
            }
        }
        // Single-layer logic
        else
        {
            if (liquidVolume.level >= maxFill)
            {
                fillVisual?.SetActive(false);
                complete = true;
                return;
            }

            float newLevel = Mathf.Min(liquidVolume.level + fillAmount, maxFill);
            liquidVolume.level = newLevel;

            if (showFillVisual && fillBar != null)
            {
                fillBar.fillAmount = newLevel / maxFill;
            }

            if (liquidVolume.level >= maxFill)
            {
                PlayerEvents.PlayerFilledCollider.Invoke(this);
                OnFill.Invoke();
                complete = true;
                enabled = false;
            }
        }
    }
}
