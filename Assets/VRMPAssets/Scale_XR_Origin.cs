using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using XRMultiplayer;

public class Scale_XR_Origin : MonoBehaviour
{
    const float XRCAMY = 1.36144f;
    const float MOVESPEED = 2.5f;
    const float POPOUTDIST = 0.7f;

    [SerializeField] float _scale = 1f;
    [SerializeField] GameObject[] applyScaleOn;
    [SerializeField] XROrigin xROrigin;
    [SerializeField] DynamicMoveProvider dynamicMoveProvider;
    [SerializeField] PopoutUI popoutUI;


    void Awake()
    {
        Vector3 newScale = new Vector3(1, 1, 1);
        foreach(var go in applyScaleOn)
        {
            go.transform.localScale = newScale * _scale;
        }
        xROrigin.CameraYOffset = XRCAMY * _scale;
        dynamicMoveProvider.moveSpeed = MOVESPEED * _scale;
        popoutUI.SetDistanceFromFace(POPOUTDIST * _scale);
    }
}
