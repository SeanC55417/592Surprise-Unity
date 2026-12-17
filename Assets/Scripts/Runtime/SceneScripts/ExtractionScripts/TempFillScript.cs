using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using LiquidVolumeFX;


public class TempFillScript : MonoBehaviour
{
    [SerializeField] private LiquidVolume TransferLiquidVolume; // Reference to the graduated cylinder's LiquidVolume
    [SerializeField] private LiquidVolume ReceiveLiquidVolume; // Reference to the beaker's LiquidVolume
    public bool hasFilled = false; // Flag to track if the liquid has been poured
    private void OnTriggerEnter(Collider other)
{

    // Check if the collided object is the graduated cylinder
    if (other.CompareTag("Filter"))
    {
        PourLiquid();

    }
}


    void PourLiquid()
    {
        //FindObjectOfType<StepGuide>().CompleteStep();
        Debug.LogError("COLLIDERD");
        ReceiveLiquidVolume.level = 0.30f; // Transfer the liquid
        TransferLiquidVolume.level = 0; // Empty the Beaker
        hasFilled = true;

    }
}

