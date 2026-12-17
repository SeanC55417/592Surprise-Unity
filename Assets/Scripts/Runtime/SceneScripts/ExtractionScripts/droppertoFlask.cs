using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using LiquidVolumeFX;

public class DropperToFlask : MonoBehaviour
{
    [SerializeField] private LiquidVolume TransferLiquidVolume; // Reference to the graduated cylinder's LiquidVolume
    private bool hasTriggered = false; // Flag to check if the trigger has already occurred
    public bool hasTaken = false; // Flag to track if the liquid has been taken by the dropper
    private void OnTriggerEnter(Collider other)
    {
        // Check if the trigger hasn't been fired already and if the other object is the dropper
        if (!hasTriggered && other.CompareTag("Dropper"))
        {
            hasTriggered = true; // Set the flag to true so it won't trigger again
            PourLiquid(); // Pour liquid when triggered
        }
    }

    void PourLiquid()
    {
        //FindObjectOfType<StepGuide>().CompleteStep();
        Debug.LogError("COLLIDERD");
        TransferLiquidVolume.level = 0; // Empty the Beaker
        hasTaken = true;
    }
}
