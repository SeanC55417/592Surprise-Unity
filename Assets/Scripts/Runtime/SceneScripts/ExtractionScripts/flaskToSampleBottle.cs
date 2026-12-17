
using LiquidVolumeFX;
using UnityEngine;

public class flaskToSampleBottle : MonoBehaviour
{
    [SerializeField] private LiquidVolume ReceiveLiquidVolume; // Reference to the beaker's LiquidVolume
    public bool hasDropped = false; // Flag to track if the liquid has been poured
    private void OnTriggerEnter(Collider other)
{
    // Check if the collided object is the graduated cylinder
    if (other.CompareTag("Dropper"))
    {
        PourLiquid();            
    }
}


    void PourLiquid()
    {
        //FindObjectOfType<StepGuide>().CompleteStep();
        ReceiveLiquidVolume.level = 0.25f; // Transfer the liquid
        hasDropped = true;
    }
}