using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
public class ComputerSetup : MonoBehaviour
{
    [Header("Computer Setup")]
    [Header("Step 1: Click Buttons")]
    public Button[] buttonsToClick;
    public UnityEvent OnCompleteStep1;
    public bool Step1Active = false;

    void Update()
    {
        if (!Step1Active) return;

        // Each cover destroys itself when clicked. Both screens have the same name.
        foreach (Button button in buttonsToClick)
            if (button != null) return;

        Step1Active = false;
        OnCompleteStep1.Invoke();
    }

    public void StartStep1()
    {
        Step1Active = true;
        Debug.Log("Step 1 started: Click buttons to set up the computer.");
        foreach (Button button in buttonsToClick)
        {
            if (button != null) button.GetComponent<ButtonFlash>()?.StartFlashing();
        }
    }
}
