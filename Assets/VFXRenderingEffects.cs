using System.Collections;
using UnityEngine;

public class VFXRenderingEffects : MonoBehaviour
{
    [SerializeField] private bool startWithFog = false;
    private float _cachedFogDensity;
    private Color _cachedFogColor;
    private FogMode _cachedFogMode;
    
    
    void Start()
    {

        if (!startWithFog) return;
        _cachedFogDensity = RenderSettings.fogDensity;
        _cachedFogColor = RenderSettings.fogColor;
        _cachedFogMode = RenderSettings.fogMode;
        
        SetDarkFog();
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    public void SetDarkFog()
    {
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = Color.black;
        RenderSettings.fogDensity = 0.3f;
    }

    public void FadeInDarkFog()
    {
        IEnumerator fogRoutine = FadeFog(1, true, 0.3f, Color.black, Color.black, FogMode.ExponentialSquared, FogMode.ExponentialSquared);
        StartCoroutine(fogRoutine);
    }

    public void FadeOutToNormalFog()
    {
        IEnumerator fogRoutine = FadeFog(1, false, _cachedFogDensity, Color.black, _cachedFogColor, FogMode.ExponentialSquared, _cachedFogMode);
        StartCoroutine(fogRoutine);
    }


    IEnumerator FadeFog(float speed, bool fadeIn, float toValue, Color preFadeColor, Color postFadeColor, FogMode preFadeFogMode, FogMode postFadeFogMode)
    {
        RenderSettings.fogColor = preFadeColor;
        RenderSettings.fogMode = preFadeFogMode;
        
        if (fadeIn)
        {
            while (RenderSettings.fogDensity < toValue)
            {
                RenderSettings.fogDensity += speed * Time.deltaTime;
                yield return null;
            }
        }
        else
        {
            while (RenderSettings.fogDensity > toValue)
            {
                RenderSettings.fogDensity -= speed * Time.deltaTime;
                yield return null;
            }
        }

        RenderSettings.fogColor = postFadeColor;
        RenderSettings.fogMode = postFadeFogMode;
    }
}
