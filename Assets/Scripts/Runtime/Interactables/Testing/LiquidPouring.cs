using UnityEngine;
using LiquidVolumeFX;

public class LiquidPouring : MonoBehaviour
{
    public enum PouringState
    {
        LiquidVolumeHeight,
        Angle
    }
    public bool PouringEnabled = true;
    [SerializeField] Transform pourPoint;
    [SerializeField] ParticleSystem liquidParticles;

    [SerializeField] PouringState pouringState = PouringState.LiquidVolumeHeight;
    [SerializeField] bool pourFromSourceLiquidVolume = true;

    [Header("Liquid Height Pouring")]

    [SerializeField] LiquidVolume sourceLiquidVolume;
    [SerializeField] float drainRate = 0.05f;

    [Header("Angle Pouring")]
    [SerializeField] Vector3 pourDirection = Vector3.down;
    [SerializeField] float angleThreshold = 30f;

    bool isPouring;

    void Start()
    {
        if (sourceLiquidVolume == null && pourFromSourceLiquidVolume)
        {
            sourceLiquidVolume = GetComponent<LiquidVolume>();
            if (sourceLiquidVolume == null)
            {
                Debug.LogError("No LiquidVolume found on this GameObject or its parent. Please assign a LiquidVolume.");
            }
        }
    }

    void Update()
    {
        if (!PouringEnabled || pourPoint == null) return;

        if (pouringState == PouringState.LiquidVolumeHeight)
        {
            HandleLiquidVolumeHeightPouring();
        }
        else if (pouringState == PouringState.Angle)
        {
            HandleAnglePouring();
        }
    }

    private void HandleLiquidVolumeHeightPouring()
    {
        bool shouldPour = pourPoint.position.y < sourceLiquidVolume.liquidSurfaceYPosition;
        //Debug.Log($"ShouldPour: {shouldPour}");
        if (shouldPour != isPouring) TogglePouring(shouldPour);
        if (isPouring)
        {
            DrainLiquid();
        }
    }

    private void HandleAnglePouring()
    {
        if (pourPoint == null) return;

        // Vector3 direction = pourPoint.position - transform.position;
        // float angle = Vector3.Angle(direction, pourDirection);
        // bool shouldPour = angle < angleThreshold;
        // if (shouldPour != isPouring) TogglePouring(shouldPour);


        float angle = Vector3.Angle(Vector3.down, pourPoint.up);
        bool shouldPour = angle < angleThreshold;
        if (shouldPour != isPouring) TogglePouring(shouldPour);
        // if (isPouring)
        // {
        //     DrainLiquid();
        // }
    }


    private void TogglePouring(bool pour)
    {
        isPouring = pour;
        if (pour) liquidParticles.Play();
        else liquidParticles.Stop();
    }

    private void DrainLiquid()
    {
        sourceLiquidVolume.level = Mathf.Max(0, sourceLiquidVolume.level - drainRate * Time.deltaTime);
    }

    public void enablePouring(bool enable)
    {
        PouringEnabled = enable;
    }
}
