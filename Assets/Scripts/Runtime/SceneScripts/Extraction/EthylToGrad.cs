using LiquidVolumeFX;
using UnityEngine;
using System.Collections;

public class EthylToGrad : MonoBehaviour
{
    [SerializeField] public LiquidVolume ReceiveLiquidVolume;

    public bool hasFilled = false;         
    public bool hasFilledSecond = false;   

    private bool allowSecondPour = false;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("GraduatedCylinder"))
        {
            // do first pour
            if (!hasFilled)
            {
                PourLiquid();      
                hasFilled = true;
                StartCoroutine(AllowSecondPourAfterDelay(10f)); 
            }
            else if (hasFilled && !hasFilledSecond && allowSecondPour)
            {
                PourLiquid2();     // Perform the second pouring
                hasFilledSecond = true;
            }
        }
    }

    void PourLiquid()
    {
        ReceiveLiquidVolume.level = 0.45f; // Transfer the first amount of liquid
    }

    void PourLiquid2()
    {
        ReceiveLiquidVolume.level = 0.10f; // Transfer the second amount of liquid
    }

    IEnumerator AllowSecondPourAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay); // Wait for the specified delay (10 seconds in this case)
        allowSecondPour = true; // Now allow the second pour to occur
    }
}
