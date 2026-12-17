using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class IncubatorScript : MonoBehaviour
{
    [Header("Object References")]
    [SerializeField] private Collider incubatorDoor;
    [SerializeField] private GameObject trypsinObject; 
    [SerializeField] private GameObject mediumObject; 
    
    [Header("UI Elements")]
    [SerializeField] private Image heatingProgressBar; 
    [SerializeField] private Button heatStartBtn; 

    [Header("State Variables")]
    private bool isTrypsinInside = false;
    private bool isMediumInside = false;
    private const float heatingDelay = 3f; // Heating duration
    
    public bool TrypsinAndMediumInside => isTrypsinInside && isMediumInside;
    public bool TrypsinAndMediumHeated { get; private set; } = false;

    private bool _canHeat;

    public void EnableHeating()
    {
        _canHeat = true;
    }

    public UnityEvent HeatingComplete = new UnityEvent();

    private void OnTriggerEnter(Collider other)
    {
        UpdateObjectState(other, true);
    }

    private void OnTriggerExit(Collider other)
    {
        UpdateObjectState(other, false);
    }

    private void UpdateObjectState(Collider other, bool isInside)
    {
        if (other.gameObject == trypsinObject) 
            isTrypsinInside = isInside;
        else if (other.gameObject == mediumObject) 
            isMediumInside = isInside;
    }

    public void StartHeatingProcess()
    {
        if (!TrypsinAndMediumInside)
        {
            //Debug.LogWarning("Heating cannot start - Trypsin and Medium must be inside.");
            //return;
        }

        if (!_canHeat) return;

        DisableDoor(); 
        StartCoroutine(HeatIncubator());
    }

    private IEnumerator HeatIncubator()
    {
        float elapsedTime = 0f;
        heatingProgressBar.fillAmount = 0f; 

        while (elapsedTime < heatingDelay)
        {
            elapsedTime += Time.deltaTime;
            heatingProgressBar.fillAmount = elapsedTime / heatingDelay; 
            yield return null; 
        }

        TrypsinAndMediumHeated = true;
        heatingProgressBar.fillAmount = 0f; 
        EnableDoor();
        HeatingComplete.Invoke();
    }

    private void DisableDoor() {
        incubatorDoor.enabled = false;
        heatStartBtn.interactable = false;

    }
    private void EnableDoor() {
        incubatorDoor.enabled = true;
        heatStartBtn.interactable = true;
    }
}
