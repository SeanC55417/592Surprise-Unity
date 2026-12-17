using UnityEngine;

public class VFXCurves : MonoBehaviour
{

    public static VFXCurves Instance;
    public AnimationCurve SquashStretch;
    public AnimationCurve BounceIn;
    
    void Start()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(this);
            Debug.LogError("Two instances of singleton VFXCurves.cs!");
        }
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
