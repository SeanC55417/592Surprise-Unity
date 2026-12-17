using UnityEngine;

public class FumeHoodScript : MonoBehaviour
{
    public GameObject trypsin;
    public GameObject medium;

    private bool trypsinInside = false;
    private bool mediumInside = false;

    public bool BothTrypsinAndMediumInside { get; private set; } = false;

    void OnTriggerEnter(Collider other)
    {
        if (other.gameObject == trypsin)
        {
            trypsinInside = true;
        }

        if (other.gameObject == medium)
        {
            mediumInside = true;
        }
        CheckIfBothInside();
    }

    void OnTriggerExit(Collider other)
    {
        if (other.gameObject == trypsin)
        {
            trypsinInside = false;
        }

        if (other.gameObject == medium)
        {
            mediumInside = false;
        }
        CheckIfBothInside();
    }

    public void CheckIfBothInside()
    {
        BothTrypsinAndMediumInside = trypsinInside && mediumInside;
    }
}
