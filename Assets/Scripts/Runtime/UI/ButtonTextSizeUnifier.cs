using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class ButtonTextSizeUnifier : MonoBehaviour
{
    //TODO: Remove this entirely
    public Button[] buttons;

    public void UnifyButtonTextSizes()
    
    {
        if (buttons == null || buttons.Length == 0)
        {
            Debug.LogWarning("No buttons assigned!");
            return;
        }

        float smallestFontSize = float.MaxValue;

        // First pass: find the smallest auto-calculated font size
        foreach (Button button in buttons)
        {
            TextMeshProUGUI tmp = button.GetComponentInChildren<TextMeshProUGUI>();
            if (tmp != null)
            {
                // Force TextMeshPro to update its layout if needed
                if (tmp.text == "")
                {
                    button.enabled = false;
                }
                else
                {
                    tmp.ForceMeshUpdate();

                    // Use the actual rendered font size (preferredHeight is also an option for different needs)
                    float currentFontSize = tmp.fontSize;

                    if (currentFontSize < smallestFontSize)
                    {
                        smallestFontSize = currentFontSize;
                    } 
                }
            }
        }

        // Second pass: set all button texts to the smallest size
        foreach (Button button in buttons)
        {
            TextMeshProUGUI tmp = button.GetComponentInChildren<TextMeshProUGUI>();
            if (tmp != null)
            {
                tmp.enableAutoSizing = false; // Turn off autosize to lock it
                tmp.fontSize = smallestFontSize;
            }
            
            if (tmp.text == "")
            {
                button.enabled = false;
                Debug.Log("Disabling button?");
                button.interactable = false;
                button.gameObject.SetActive(false);
            }
            else
            {
                button.enabled = true;
                Debug.Log("Enabling button?");
                button.interactable = true;
                button.gameObject.SetActive(true);
            }
        }
    }
}