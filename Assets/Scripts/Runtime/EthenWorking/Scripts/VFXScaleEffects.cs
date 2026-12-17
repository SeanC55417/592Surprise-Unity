using System.Collections;
using UnityEngine;

public class VFXScaleEffects : MonoBehaviour
{
    public static VFXScaleEffects Instance;
    
    private IEnumerator _currentSquashStretchRoutine;
    private Vector3 _snapCachedScale;
    private GameObject _snapCachedObject;

    private IEnumerator _UIBounceRoutine;
    private Vector3 _UICachedScale;
    private GameObject _UICachedObject;

 
    void Start()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Debug.LogError("Two Instances of singleton VFXScaleEffects.cs!");
            Destroy(this);
        }
    }

    IEnumerator SquashStretch(GameObject obj, AnimationCurve curve, Vector3 initialScale, float sampleRate)
    {
        
        float curSample = 0.0f;
        while (curSample < 1.0f)
        {
            yield return new WaitForSeconds(sampleRate);
            float sampledScale = curve.Evaluate(curSample);
            
            // Up/Down axis
            float modifiedScaleY = initialScale.y * sampledScale;
            Vector3 modifiedScale = initialScale;
            modifiedScale.y = modifiedScaleY;
            
            // Forward/Right axis
            float inverseModifiedScale = (1 - sampledScale) + 1;
            modifiedScale.x = initialScale.x * inverseModifiedScale;
            modifiedScale.z = initialScale.z * inverseModifiedScale;
            
            obj.transform.localScale = modifiedScale;
            curSample += sampleRate;
        }

        obj.transform.localScale = initialScale;
    }
    
    public void SquashStretchGameObject(GameObject obj)
    {
        //  Reset cached values in case we interrupt
        if (_currentSquashStretchRoutine != null) StopCoroutine(_currentSquashStretchRoutine);
        if (_snapCachedObject != null) _snapCachedObject.transform.localScale = _snapCachedScale;
        
        
        // Cache our values and start squash/stretch
        _snapCachedObject = obj;
        _snapCachedScale = obj.transform.localScale;
        _currentSquashStretchRoutine = SquashStretch(obj, VFXCurves.Instance.SquashStretch, _snapCachedScale, 1/60f);
        StartCoroutine(_currentSquashStretchRoutine);
    }

    public void BounceInObject(GameObject obj, Vector3 scale)
    {
        //  Reset cached values in case we interrupt
        if (_UIBounceRoutine != null) StopCoroutine(_UIBounceRoutine);
        _UICachedObject = obj;
        _UICachedObject.transform.localScale = scale;

        Debug.Log($"Bounce in object cached scale: {_UICachedScale}");

        // Cache our values and start squash/stretch
        _UICachedObject = obj;
        _UICachedScale = obj.transform.localScale;
        _UIBounceRoutine = SquashStretch(obj, VFXCurves.Instance.BounceIn, _UICachedScale, 1 / 120f);
        StartCoroutine(_UIBounceRoutine);
    }


}
