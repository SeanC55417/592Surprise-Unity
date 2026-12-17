using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using LiquidVolumeFX;

public class GradToFlask : MonoBehaviour
{
    [SerializeField] private LiquidVolume TransferLiquidVolume; // Reference to the graduated cylinder's LiquidVolume
    [SerializeField] private LiquidVolume ReceiveLiquidVolume; // Reference to the beaker's LiquidVolume
    private bool hasTriggered = false; // Flag to check if the trigger has already occurred
    public bool hasFilled = false; // Flag to track if the liquid has been poured
    private void OnTriggerEnter(Collider other)
    {
        // Check if the trigger hasn't been fired already and if the other object is the graduated cylinder
        if (!hasTriggered && other.CompareTag("GraduatedCylinder"))
        {
            hasTriggered = true; // Set the flag to true so it won't trigger again
            PourLiquid(); // Pour liquid when triggered
        }

    }

    void PourLiquid()
    {
        //FindObjectOfType<StepGuide>().CompleteStep();
        Debug.LogError("COLLIDERD");
        ReceiveLiquidVolume.level = 0.10f; // Transfer the liquid to the beaker
        TransferLiquidVolume.level = 0; // Empty the graduated cylinder
        hasFilled = true;
    }
}
