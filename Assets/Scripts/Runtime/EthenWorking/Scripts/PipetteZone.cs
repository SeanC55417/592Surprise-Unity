using System;
using System.Collections.Generic;
using LiquidVolumeFX;
using UnityEngine;

public class PipetteZone : MonoBehaviour
{
    public bool ZoneActive = false;
    public bool ZoneUsable = true;
    private bool _pipette = false;
    private int _authorizedPipetteOverlapCount;
    
    [SerializeField] private LiquidVolume drainVolume;
    [SerializeField] private LiquidVolume fillVolume;
    [SerializeField] private float transferRate = 1.0f;
    [SerializeField] private float targetTransfer = 0f;
    [SerializeField] private bool setDrainedAlphaToZero = true;
    [SerializeField] private bool setFilledToDrainColor = true;
    [SerializeField] private float fillTransferModifier;
    [SerializeField] private float drainTransferModifier;
    
    public GameObject authorizedPipette;
    

    void OnEnable()
    {
        PlayerEvents.PlayerUsedObject.AddListener(StartPipette);
        PlayerEvents.PlayerStoppedUsingObject.AddListener(StopPipette);
    }

    void OnDisable()
    {
        PlayerEvents.PlayerUsedObject.RemoveListener(StartPipette);
        PlayerEvents.PlayerStoppedUsingObject.RemoveListener(StopPipette);
    }

    void FixedUpdate()
    {
        if(_pipette)
            DoPipette();
    }

    public void SetPippeteConfig(PipetteConfig config)
    {
        authorizedPipette = config.AuthorizedPipette;
        drainVolume = config.DrainVolume;
        fillVolume = config.FillVolume;
        transferRate = config.TransferRate;
        targetTransfer = config.TargetTransfer;
        fillTransferModifier = config.FillTransferModifier;
        drainTransferModifier = config.DrainTransferModifier;
        setDrainedAlphaToZero = config.SetDrainedAlphaToZero;
        setFilledToDrainColor = config.SetFilledColorToDrained;

        if (config.ClearFillVolume) fillVolume.level = 0;
        ZoneUsable = true;

    }
    private void OnTriggerEnter(Collider other)
    {
        bool isAuthorizedPipette = IsAuthorizedPipetteObject(other.gameObject);
        Debug.Log($"Entered pipette zone. other={other.gameObject.name}, authorized={(authorizedPipette ? authorizedPipette.name : "unassigned")}, isAuthorized={isAuthorizedPipette}");

        if (isAuthorizedPipette)
        {
            _authorizedPipetteOverlapCount++;
            ZoneActive = true;
            Debug.Log($"ZoneActive TRUE: {gameObject.name}, overlapCount={_authorizedPipetteOverlapCount}");
        }
    }

    private void OnTriggerExit(Collider other)
    {
        bool isAuthorizedPipette = IsAuthorizedPipetteObject(other.gameObject);
        Debug.Log($"Exited pipette zone. other={other.gameObject.name}, authorized={(authorizedPipette ? authorizedPipette.name : "unassigned")}, isAuthorized={isAuthorizedPipette}");

        if (!isAuthorizedPipette) return;

        _authorizedPipetteOverlapCount = Mathf.Max(0, _authorizedPipetteOverlapCount - 1);
        ZoneActive = _authorizedPipetteOverlapCount > 0;
        Debug.Log($"ZoneActive {ZoneActive}: {gameObject.name}, overlapCount={_authorizedPipetteOverlapCount}");
    }

    private void StartPipette(GameObject pipette)
    {
        if (!ZoneActive || !ZoneUsable) return;
        fillVolume.finalAlphaMultiplier = 1.0f;
        drainVolume.finalAlphaMultiplier = 1.0f;
        _pipette = true;
    }

    private void StopPipette(GameObject pipette)
    {
        _pipette = false;
    }

    private void DoPipette()
    {
        if (!ZoneUsable) return;
        fillVolume.level += transferRate * fillTransferModifier * 1/60f;
        drainVolume.level -= transferRate * drainTransferModifier * 1/60f;

        if (setFilledToDrainColor)
        {
            fillVolume.liquidColor1 = drainVolume.liquidColor1;
            fillVolume.liquidColor2 = drainVolume.liquidColor1;
            //fillVolume.
        }

        if (drainVolume.level <= targetTransfer && ZoneUsable)
        {
            Debug.Log($"Finished pipetting from: {this.gameObject.name}");
            ZoneUsable = false;
            ZoneActive = false;
            _pipette = false;
            PlayerEvents.PlayerPipetted.Invoke(authorizedPipette, this);
            if (setDrainedAlphaToZero) drainVolume.finalAlphaMultiplier = 0.0f;
        }
    }

    private bool IsAuthorizedPipetteObject(GameObject candidate)
    {
        if (candidate == null || authorizedPipette == null) return false;
        if (candidate == authorizedPipette) return true;

        Transform candidateTransform = candidate.transform;
        Transform authorizedTransform = authorizedPipette.transform;
        return candidateTransform.IsChildOf(authorizedTransform) || authorizedTransform.IsChildOf(candidateTransform);
    }
}

[System.Serializable]
public class PipetteConfig
{
    public GameObject AuthorizedPipette; // Make sure you reference the pipette layer component w/collider
    public LiquidVolume FillVolume;
    public LiquidVolume DrainVolume;
    public float TransferRate = 1;
    public float TargetTransfer = 0; // 0-1
    public float FillTransferModifier = 1;
    public float DrainTransferModifier = 1;
    public bool SetDrainedAlphaToZero = true;
    public bool SetFilledColorToDrained = true;
    public bool ClearFillVolume = false;

}
